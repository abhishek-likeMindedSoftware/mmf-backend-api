using System.Globalization;
using System.Net.Mail;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.WorkItems;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Records;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Records;

/// <inheritdoc cref="IProfileService"/>
public sealed class ProfileService : IProfileService
{
    private const string SourceSchool = "School record (DESE)";
    private const string SourceYou = "You";
    private const string SourceAccount = "Your account";
    private const int ReasonMin = 10;
    private const int ReasonMax = 500;
    private const int MaxPriorities = 3;
    private const int MaxInterestAreas = 5;

    /// <summary>The facts that come from the school record: a change goes to DHE as a correction, with a reason.</summary>
    private static readonly string[] CorrectableFields = ["FirstName", "MiddleName", "LastName", "DateOfBirth", "HighSchool", "GraduationYear", "Address"];

    private static readonly (string Code, string Label)[] Regions =
    [
        (nameof(Region.MetroBoston), "Metro Boston"), (nameof(Region.Northeast), "Northeast"), (nameof(Region.Southeast), "Southeast"),
        (nameof(Region.Central), "Central Massachusetts"), (nameof(Region.Western), "Western Massachusetts"),
    ];

    private readonly IRecordsRepository _records;
    private readonly WorkItemFactory _workItems;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public ProfileService(IRecordsRepository records, WorkItemFactory workItems, IUnitOfWork unitOfWork, ICurrentUser currentUser, IClock clock)
    {
        _records = records;
        _workItems = workItems;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<ServiceResult<ProfileDto>> GetAsync(CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<ProfileDto>.Forbidden();
        var student = await _records.FindStudentAsync(studentId, cancellationToken);
        return student is null ? ServiceResult<ProfileDto>.NotFound("We could not find your record.") : ServiceResult<ProfileDto>.Ok(await BuildAsync(student, cancellationToken));
    }

    public async Task<ServiceResult<ProfileDto>> UpdateContactAsync(UpdateContactRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<ProfileDto>.Forbidden();
        if (_currentUser.IsPreview) return ServiceResult<ProfileDto>.Forbidden("Preview is read only.", ErrorCodes.PreviewReadOnly);
        var student = await _records.FindStudentAsync(studentId, cancellationToken);
        if (student is null) return ServiceResult<ProfileDto>.NotFound("We could not find your record.");

        var errors = new Dictionary<string, string[]>();
        if (request.Email is not null && !ValidEmail(request.Email)) errors["email"] = ["Enter a valid email address."];
        var phone = NormalizePhone(request.MobilePhone, out var phoneOk);
        if (!phoneOk) errors["mobilePhone"] = ["Enter a 10-digit US phone number."];
        if (request.PreferredLanguage is not null
            && (await _records.GetLookupValuesAsync(LookupCategories.Language, cancellationToken)).All(l => l.Code != request.PreferredLanguage))
        {
            errors["preferredLanguage"] = ["Choose one of the supported languages."];
        }

        if (errors.Count > 0) return ServiceResult<ProfileDto>.ValidationFailed(errors);
        if (request.SmsOptIn == true && phone is null) return ServiceResult<ProfileDto>.Invalid(ErrorCodes.NotifySmsNeedsMobile, "Add a mobile number to get text messages.");

        // The contact form always sends the preferred name and the mobile number: an empty one clears it.
        student.PreferredName = string.IsNullOrWhiteSpace(request.PreferredName) ? null : request.PreferredName.Trim()[..Math.Min(60, request.PreferredName.Trim().Length)];
        if (request.Email is not null) student.Email = request.Email.Trim();
        student.MobilePhone = phone;
        if (phone is null) student.SmsOptIn = false;
        else if (request.SmsOptIn is { } sms) student.SmsOptIn = sms;
        if (request.PreferredLanguage is not null) student.PreferredLanguage = request.PreferredLanguage;
        student.ProfileCompletenessPercent = Completeness(student);
        AddEvent(student, "You updated your contact details.");
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<ProfileDto>.Ok(await BuildAsync(student, cancellationToken));
    }

    public Task<ServiceResult<ProfileDto>> ChangeAddressAsync(AddressChangeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Line1) || string.IsNullOrWhiteSpace(request.City) || string.IsNullOrWhiteSpace(request.State) || string.IsNullOrWhiteSpace(request.PostalCode))
        {
            return Task.FromResult(ServiceResult<ProfileDto>.ValidationFailed(new Dictionary<string, string[]> { ["line1"] = ["Enter your full address."] }));
        }

        var requested = string.Join(", ", new[] { request.Line1.Trim(), request.Line2?.Trim(), request.City.Trim(), $"{request.State.Trim()} {request.PostalCode.Trim()}" }.Where(p => !string.IsNullOrEmpty(p)));
        return CorrectAsync("Address", requested, "Address change from the profile page.", null, cancellationToken);
    }

    public Task<ServiceResult<ProfileDto>> RequestCorrectionAsync(CorrectionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var field = CorrectableFields.FirstOrDefault(f => string.Equals(f, request.FieldName, StringComparison.OrdinalIgnoreCase));
        if (field is null)
        {
            return Task.FromResult(ServiceResult<ProfileDto>.ValidationFailed(new Dictionary<string, string[]> { ["fieldName"] = ["That detail cannot be corrected here."] }));
        }

        return CorrectAsync(field, request.RequestedValue ?? string.Empty, request.Reason ?? string.Empty, request.DocumentId, cancellationToken);
    }

    public async Task<ServiceResult<PreferencesDto>> PreferencesAsync(CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<PreferencesDto>.Forbidden();
        var student = await _records.FindStudentAsync(studentId, cancellationToken);
        return student is null ? ServiceResult<PreferencesDto>.NotFound("We could not find your record.") : ServiceResult<PreferencesDto>.Ok(ToPreferences(student.Preference));
    }

    public async Task<ServiceResult<PreferencesDto>> SavePreferencesAsync(PreferencesDto request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<PreferencesDto>.Forbidden();
        if (_currentUser.IsPreview) return ServiceResult<PreferencesDto>.Forbidden("Preview is read only.", ErrorCodes.PreviewReadOnly);
        var student = await _records.FindStudentAsync(studentId, cancellationToken);
        if (student is null) return ServiceResult<PreferencesDto>.NotFound("We could not find your record.");

        var priorities = (request.Priorities ?? []).ToList();
        var priorityCodes = (await _records.GetLookupValuesAsync(LookupCategories.Priority, cancellationToken)).Select(l => l.Code).ToHashSet(StringComparer.Ordinal);
        if (priorities.Count > MaxPriorities || priorities.Distinct().Count() != priorities.Count || priorities.Any(p => !priorityCodes.Contains(p)))
        {
            return ServiceResult<PreferencesDto>.ValidationFailed(new Dictionary<string, string[]> { ["priorities"] = ["Pick up to three, each only once."] });
        }

        var areas = (await _records.GetInterestAreasAsync(cancellationToken)).ToList();
        var chosenAreas = (request.InterestAreaCodes ?? []).Distinct().Take(MaxInterestAreas).Select(c => areas.FirstOrDefault(a => a.Code == c)).OfType<InterestArea>().ToList();
        var regions = (request.RegionCodes ?? []).Distinct().Where(c => Regions.Any(r => r.Code == c)).ToList();

        var preference = student.Preference ??= new StudentPreference { StudentId = studentId };
        preference.Priority1Code = priorities.ElementAtOrDefault(0);
        preference.Priority2Code = priorities.ElementAtOrDefault(1);
        preference.Priority3Code = priorities.ElementAtOrDefault(2);
        preference.InterestAreas.Clear();
        foreach (var area in chosenAreas) preference.InterestAreas.Add(area);
        preference.RegionsCsv = regions.Count == 0 ? null : string.Join(',', regions);
        if (request.HousingInterest is { } housing) preference.HousingInterest = housing;
        student.ProfileCompletenessPercent = Completeness(student);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<PreferencesDto>.Ok(ToPreferences(preference));
    }

    // ---------- corrections ----------

    private async Task<ServiceResult<ProfileDto>> CorrectAsync(string field, string requested, string reason, Guid? documentId, CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<ProfileDto>.Forbidden();
        if (_currentUser.IsPreview) return ServiceResult<ProfileDto>.Forbidden("Preview is read only.", ErrorCodes.PreviewReadOnly);
        var student = await _records.FindStudentAsync(studentId, cancellationToken);
        if (student is null) return ServiceResult<ProfileDto>.NotFound("We could not find your record.");

        reason = reason.Trim();
        if (reason.Length is < ReasonMin or > ReasonMax)
        {
            return ServiceResult<ProfileDto>.Invalid(ErrorCodes.ProfileReasonLength, $"Tell us why in {ReasonMin} to {ReasonMax} characters.");
        }

        if (string.IsNullOrWhiteSpace(requested))
        {
            return ServiceResult<ProfileDto>.ValidationFailed(new Dictionary<string, string[]> { ["requestedValue"] = ["Enter what it should say."] });
        }

        var open = await _records.GetOpenCorrectionsAsync(studentId, cancellationToken);
        if (open.Any(r => r.FieldName == field))
        {
            return ServiceResult<ProfileDto>.Conflict(ErrorCodes.ProfileCorrectionOpen, "You already asked DHE to correct this. We will email you when it is done.");
        }

        StudentDocument? support = documentId is { } id ? await _records.FindDocumentAsync(studentId, id, cancellationToken) : null;
        var request = new ProfileChangeRequest
        {
            StudentId = studentId, FieldName = field, CurrentValue = CurrentValue(student, field), RequestedValue = requested.Trim(), Reason = reason,
            SupportingDocumentId = support?.Id, Status = ChangeRequestStatus.Submitted,
        };
        _records.AddCorrection(request);
        var item = await _workItems.AddAsync(
            WorkItemType.ProfileCorrection, Priority.Normal, $"{student.FirstName} {student.LastName} asked to change {field}", studentId, nameof(ProfileChangeRequest), request.Id, cancellationToken);
        request.WorkQueueItemId = item.Id;
        AddEvent(student, $"You asked DHE to correct your {Words(field)}.");
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<ProfileDto>.Ok(await BuildAsync(student, cancellationToken));
    }

    // ---------- building the view ----------

    private async Task<ProfileDto> BuildAsync(Student student, CancellationToken cancellationToken)
    {
        var open = await _records.GetOpenCorrectionsAsync(student.Id, cancellationToken);
        var priorityLabels = (await _records.GetLookupValuesAsync(LookupCategories.Priority, cancellationToken)).ToDictionary(l => l.Code, l => l.Label);
        var languageLabels = (await _records.GetLookupValuesAsync(LookupCategories.Language, cancellationToken)).ToDictionary(l => l.Code, l => l.Label);
        var areaLabels = (await _records.GetInterestAreasAsync(cancellationToken)).ToDictionary(a => a.Code, a => a.Name);
        var preference = student.Preference;

        ProfileFieldDto Field(string name, string label, string? value, string source, bool editable = false, bool review = false, string? display = null, string? help = null) =>
            new(name, label, value, display ?? value, source, editable, review, help,
                open.FirstOrDefault(r => r.FieldName == name) is { } r ? new PendingCorrectionDto(r.RequestedValue, r.CreatedAt, r.Status.ToString()) : null);

        string Names(IEnumerable<string> codes, IReadOnlyDictionary<string, string> labels) => string.Join(", ", codes.Select(c => labels.GetValueOrDefault(c, c)));
        var priorities = Names(Priorities(preference), priorityLabels);
        var interests = Names((preference?.InterestAreas ?? []).Select(a => a.Code), areaLabels);
        var regionText = Names(RegionCodes(preference), Regions.ToDictionary(r => r.Code, r => r.Label));
        var address = string.Join(", ", new[] { student.AddressLine1, student.AddressLine2, student.City, $"{student.State} {student.PostalCode}" }.Where(p => !string.IsNullOrWhiteSpace(p)));
        const string NotChosen = "Not chosen yet";

        var hints = new List<string>();
        if (string.IsNullOrWhiteSpace(student.PreferredName)) hints.Add("Add a preferred name for greetings.");
        if (string.IsNullOrWhiteSpace(student.MobilePhone)) hints.Add("Add a mobile number so colleges can reach you.");
        if (Priorities(preference).Count == 0) hints.Add("Choose your priorities to sort your offers.");
        if (preference is null || preference.InterestAreas.Count == 0) hints.Add("Pick the subjects you like.");

        var sections = new List<ProfileSectionViewDto>
        {
            new("Identity",
            [
                Field("FirstName", "Legal first name", student.FirstName, SourceSchool, review: true, help: "Your legal name comes from your school record."),
                Field("MiddleName", "Middle name", student.MiddleName, SourceSchool, review: true),
                Field("LastName", "Legal last name", student.LastName, SourceSchool, review: true),
                Field("PreferredName", "Preferred name", student.PreferredName, SourceYou, editable: true, help: "We use this in greetings."),
                Field("DateOfBirth", "Date of birth", student.DateOfBirth.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), SourceSchool, review: true,
                    display: student.DateOfBirth.ToString("MMMM d, yyyy", CultureInfo.GetCultureInfo("en-US"))),
            ]),
            new("School",
            [
                Field("Sasid", "SASID", student.Sasid, SourceSchool, display: $"******{student.Sasid[^Math.Min(4, student.Sasid.Length)..]}", help: "Shown with only the last four digits."),
                Field("HighSchool", "High school", student.HighSchool?.Name, SourceSchool, review: true),
                Field("GraduationYear", "Graduation year", student.GraduationYear.ToString(CultureInfo.InvariantCulture), SourceSchool, review: true),
            ]),
            new("Contact",
            [
                Field("Address", "Address", address, SourceSchool, editable: true, review: true, help: "A change to your address goes to DHE for review."),
                Field("Email", "Email", student.Email, SourceAccount, editable: true, help: "Colleges use this to reach you."),
                Field("MobilePhone", "Mobile phone", student.MobilePhone, SourceYou, editable: true, display: PhoneDisplay(student.MobilePhone)),
                Field("SmsOptIn", "Text messages", student.SmsOptIn ? "true" : "false", SourceYou, editable: true, display: student.SmsOptIn ? "On" : "Off"),
                Field("PreferredLanguage", "Preferred language", student.PreferredLanguage, SourceYou, editable: true, display: languageLabels.GetValueOrDefault(student.PreferredLanguage, student.PreferredLanguage)),
            ]),
            new("Preferences",
            [
                Field("Priorities", "What matters most", priorities, SourceYou, editable: true, display: priorities.Length == 0 ? NotChosen : priorities),
                Field("InterestAreas", "Subjects you like", interests, SourceYou, editable: true, display: interests.Length == 0 ? NotChosen : interests),
                Field("Regions", "Where you would like to study", regionText, SourceYou, editable: true, display: regionText.Length == 0 ? NotChosen : regionText),
                Field("HousingInterest", "Housing", preference?.HousingInterest.ToString(), SourceYou, editable: true, display: preference is null ? NotChosen : preference.HousingInterest.ToString()),
            ]),
        };
        return new ProfileDto(Completeness(student), hints, sections);
    }

    // ---------- small helpers ----------

    /// <summary>Preferred name 10, email 20, mobile 20, text choice 10, language 10, priorities 15, interest areas 15.</summary>
    internal static int Completeness(Student s)
    {
        var percent = 0;
        if (!string.IsNullOrWhiteSpace(s.PreferredName)) percent += 10;
        if (!string.IsNullOrWhiteSpace(s.Email)) percent += 20;
        if (!string.IsNullOrWhiteSpace(s.MobilePhone)) percent += 20;
        if (s.SmsOptIn || !string.IsNullOrWhiteSpace(s.MobilePhone)) percent += 10;
        if (!string.IsNullOrWhiteSpace(s.PreferredLanguage)) percent += 10;
        if (Priorities(s.Preference).Count > 0) percent += 15;
        if (s.Preference is { InterestAreas.Count: > 0 }) percent += 15;
        return percent;
    }

    private static List<string> Priorities(StudentPreference? p) =>
        new[] { p?.Priority1Code, p?.Priority2Code, p?.Priority3Code }.OfType<string>().ToList();

    private static List<string> RegionCodes(StudentPreference? p) =>
        string.IsNullOrWhiteSpace(p?.RegionsCsv) ? [] : p.RegionsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static PreferencesDto ToPreferences(StudentPreference? p) =>
        new(Priorities(p), (p?.InterestAreas ?? []).Select(a => a.Code).ToList(), RegionCodes(p), p?.HousingInterest);

    private static string CurrentValue(Student s, string field) => field switch
    {
        "FirstName" => s.FirstName,
        "MiddleName" => s.MiddleName ?? string.Empty,
        "LastName" => s.LastName,
        "DateOfBirth" => s.DateOfBirth.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        "HighSchool" => s.HighSchool?.Name ?? string.Empty,
        "GraduationYear" => s.GraduationYear.ToString(CultureInfo.InvariantCulture),
        "Address" => string.Join(", ", new[] { s.AddressLine1, s.AddressLine2, s.City, $"{s.State} {s.PostalCode}" }.Where(p => !string.IsNullOrWhiteSpace(p))),
        _ => string.Empty,
    };

    private static string Words(string field) => field switch
    {
        "FirstName" => "legal first name", "MiddleName" => "middle name", "LastName" => "legal last name", "DateOfBirth" => "date of birth",
        "HighSchool" => "high school", "GraduationYear" => "graduation year", "Address" => "address", _ => field,
    };

    private void AddEvent(Student student, string summary) =>
        _records.AddEvent(new ClaimEvent { StudentId = student.Id, EventType = ClaimEventType.ProfileUpdated, Summary = summary, ActorType = ActorType.Student, OccurredAt = _clock.UtcNow });

    private static bool ValidEmail(string email)
    {
        try
        {
            var address = new MailAddress(email.Trim());
            return address.Address == email.Trim() && address.Host.Contains('.', StringComparison.Ordinal);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>"(978) 555-0142" and "+19785550142" both become "+19785550142"; empty is null; anything else is not ok.</summary>
    private static string? NormalizePhone(string? phone, out bool ok)
    {
        ok = true;
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (digits.Length == 11 && digits[0] == '1') digits = digits[1..];
        if (digits.Length == 10) return "+1" + digits;
        ok = false;
        return null;
    }

    private static string? PhoneDisplay(string? phone) =>
        phone is { Length: 12 } && phone.StartsWith("+1", StringComparison.Ordinal) ? $"({phone[2..5]}) {phone[5..8]}-{phone[8..]}" : phone;
}
