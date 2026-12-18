using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Reference;
using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Application.Services.Students;

/// <inheritdoc cref="IStudentImportService"/>
public sealed partial class StudentImportService : IStudentImportService
{
    public const int MaxRows = 5000;

    private const int SasidLength = 10;
    private const int NameMax = 60;
    private const int SuffixMax = 10;
    private const int AddressMax = ReferenceFieldRules.AddressLineMax;
    private const int CityMax = 80;
    private const int EmailMax = 150;
    private const int PhoneMax = 20;
    private const int DeseRecordIdMax = 40;
    private const int PostalCodeLength = 5;
    private const int MaxReasonLength = 200;
    private const int FirstBirthYear = 1980;
    private const int FirstGraduationYear = 2000;
    private const int LastGraduationYear = 2100;
    private const string TemplateSheet = "Students";
    private const string TemplateFileName = "students-import-template.xlsx";

    private static readonly IReadOnlyList<string> Languages = StudentManageLimits.Languages;

    // Column keys (see SheetTable.Key). The first of each is the heading the template uses.
    private static readonly string[] Sasid = ["SASID"];
    private static readonly string[] FirstName = ["FIRSTNAME"];
    private static readonly string[] MiddleName = ["MIDDLENAME"];
    private static readonly string[] LastName = ["LASTNAME"];
    private static readonly string[] Suffix = ["SUFFIX"];
    private static readonly string[] PreferredName = ["PREFERREDNAME"];
    private static readonly string[] DateOfBirth = ["DATEOFBIRTH", "DOB", "BIRTHDATE"];
    private static readonly string[] HighSchoolCode = ["HIGHSCHOOLCODE", "DESEORGCODE", "SCHOOLCODE"];
    private static readonly string[] GraduationYear = ["GRADUATIONYEAR", "CLASSYEAR"];
    private static readonly string[] Address1 = ["ADDRESSLINE1", "ADDRESS"];
    private static readonly string[] Address2 = ["ADDRESSLINE2"];
    private static readonly string[] City = ["CITY"];
    private static readonly string[] State = ["STATE"];
    private static readonly string[] PostalCode = ["POSTALCODE", "ZIP", "ZIPCODE"];
    private static readonly string[] Email = ["EMAIL"];
    private static readonly string[] Phone = ["PHONE", "MOBILEPHONE", "PHONENUMBER"];
    private static readonly string[] Language = ["PREFERREDLANGUAGE", "LANGUAGE"];
    private static readonly string[] DeseRecord = ["DESERECORDID"];

    private static readonly string[] TemplateHeaders =
    [
        "SASID", "First name", "Middle name", "Last name", "Suffix", "Preferred name", "Date of birth", "High school code", "Graduation year",
        "Address line 1", "Address line 2", "City", "State", "Postal code", "Email", "Phone", "Preferred language", "DESE record id",
    ];

    private readonly IInvitationRepository _invitations;
    private readonly IStudentImportRepository _import;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly IClock _clock;
    private readonly ILogger<StudentImportService> _logger;

    public StudentImportService(
        IInvitationRepository invitations, IStudentImportRepository import, IUnitOfWork unitOfWork, ICurrentUser currentUser,
        IAuditContext auditContext, IClock clock, ILogger<StudentImportService> logger)
    {
        _invitations = invitations;
        _import = import;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _clock = clock;
        _logger = logger;
    }

    public ServiceResult<GridFile> GetTemplate() =>
        ConsoleCaller.IsStaffOperator(_currentUser)
            ? ServiceResult<GridFile>.Ok(new GridFile(
                TemplateFileName, GridFileWriter.XlsxContentType, GridFileWriter.WriteTable(GridExportFormat.Xlsx, TemplateSheet, TemplateHeaders, [])))
            : ServiceResult<GridFile>.Forbidden();

    public async Task<ServiceResult<SpreadsheetImportResultDto>> ImportAsync(
        string fileName, long length, Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(content);
        if (!ConsoleCaller.IsStaffOperator(_currentUser)) return ServiceResult<SpreadsheetImportResultDto>.Forbidden();
        if (ImportFile.Problem(fileName, length) is { } fileProblem) return FileProblem(fileProblem);

        SheetTable table;
        try
        {
            table = SheetTable.Read(fileName, content);
        }
        catch (FormatException ex)
        {
            return FileProblem(ex.Message);
        }

        if (!table.Has(Sasid)) return FileProblem("The first row needs a SASID column.");
        if (table.Rows.Count == 0) return FileProblem("The file has no rows under the column headings.");
        if (table.Rows.Count > MaxRows) return FileProblem($"Import at most {MaxRows} rows at a time.");

        var sasids = table.Rows.Select(r => NormalizeSasid(r.Get(Sasid))).OfType<string>().Distinct().ToList();
        var students = (await _invitations.FindStudentsBySasidAsync(sasids, cancellationToken)).ToDictionary(s => s.Sasid);
        var schools = await _import.FindHighSchoolIdsAsync(
            table.Rows.Select(r => r.Get(HighSchoolCode)).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), cancellationToken);
        var emails = table.Rows.Select(r => r.Get(Email)).Where(e => e.Length > 0).Select(AccountRules.NormalizeEmail).Distinct().ToList();
        var emailOwners = (await _invitations.FindStudentEmailsAsync(emails, cancellationToken)).ToLookup(o => o.Email, o => o.StudentId);
        var keys = table.Rows.Select(r => r.Get(DeseRecord)).Where(k => k.Length > 0).Distinct().ToList();
        var keyOwners = (await _import.FindDeseRecordOwnersAsync(keys, cancellationToken)).ToLookup(o => o.DeseRecordId, o => o.StudentId);

        var today = DateOnly.FromDateTime(_clock.EasternNow);
        var skipped = new List<SkippedItemDto>();
        var seenSasids = new HashSet<string>(StringComparer.Ordinal);
        var seenEmails = new HashSet<string>(StringComparer.Ordinal);
        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        var created = 0;
        var updated = 0;

        foreach (var row in table.Rows)
        {
            void Skip(string reason) => skipped.Add(new SkippedItemDto($"Row {row.Number}", reason));

            var sasid = NormalizeSasid(row.Get(Sasid));
            if (sasid is null) { Skip($"The SASID must be {SasidLength} digits."); continue; }
            if (!seenSasids.Add(sasid)) { Skip("This SASID is in the file more than once."); continue; }

            students.TryGetValue(sasid, out var student);
            if (student?.UserId is not null) { Skip("Already linked. The record changes through a correction request."); continue; }

            var (draft, problem) = Parse(row, schools, today);
            if (draft is null) { Skip(problem!); continue; }

            if (student is null && MissingForNew(draft) is { Length: > 0 } missing)
            {
                Skip($"A new student needs: {missing}.");
                continue;
            }

            var id = student?.Id ?? Guid.Empty;
            if (draft.Email is not null && (emailOwners[draft.Email].Any(owner => owner != id) || !seenEmails.Add(draft.Email)))
            {
                Skip("Another student has this email address. Each student needs their own.");
                continue;
            }

            if (draft.DeseRecordId is not null && (keyOwners[draft.DeseRecordId].Any(owner => owner != id) || !seenKeys.Add(draft.DeseRecordId)))
            {
                Skip("Another student has this DESE record id.");
                continue;
            }

            if (student is null)
            {
                student = new Student { Id = Guid.NewGuid(), Sasid = sasid };
                _import.Add(student);
                created++;
            }
            else
            {
                updated++;
            }

            Apply(student, draft);
            StudentAccountName.Apply(student, student.User);
        }

        if (created + updated > 0)
        {
            var reason = $"Imported students from {Path.GetFileName(fileName)}";
            _auditContext.Reason = reason.Length > MaxReasonLength ? reason[..MaxReasonLength] : reason;
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        _logger.LogInformation("Students imported: {Created} created, {Updated} updated, {Skipped} rows skipped.", created, updated, skipped.Count);
        return ServiceResult<SpreadsheetImportResultDto>.Ok(new SpreadsheetImportResultDto(created, updated, skipped));
    }

    /// <summary>The cells of a row, checked. A blank cell is null: a new student needs it, an existing one keeps its value.</summary>
    private static (Draft? Draft, string? Problem) Parse(SheetRow row, IReadOnlyDictionary<string, Guid> schools, DateOnly today)
    {
        var draft = new Draft
        {
            FirstName = SheetValues.Clean(row.Get(FirstName)),
            MiddleName = SheetValues.Clean(row.Get(MiddleName)),
            LastName = SheetValues.Clean(row.Get(LastName)),
            Suffix = SheetValues.Clean(row.Get(Suffix)),
            PreferredName = SheetValues.Clean(row.Get(PreferredName)),
            AddressLine1 = SheetValues.Clean(row.Get(Address1)),
            AddressLine2 = SheetValues.Clean(row.Get(Address2)),
            City = SheetValues.Clean(row.Get(City)),
            DeseRecordId = SheetValues.Clean(row.Get(DeseRecord)),
        };

        (string Label, string? Value, int Max)[] lengths =
        [
            ("First name", draft.FirstName, NameMax), ("Middle name", draft.MiddleName, NameMax), ("Last name", draft.LastName, NameMax),
            ("Suffix", draft.Suffix, SuffixMax), ("Preferred name", draft.PreferredName, NameMax), ("Address line 1", draft.AddressLine1, AddressMax),
            ("Address line 2", draft.AddressLine2, AddressMax), ("City", draft.City, CityMax), ("DESE record id", draft.DeseRecordId, DeseRecordIdMax),
        ];
        foreach (var (label, value, max) in lengths)
        {
            if (value is not null && value.Length > max) return (null, $"{label} is longer than {max} characters.");
        }

        if (row.Get(DateOfBirth) is { Length: > 0 } birth)
        {
            if (!SheetValues.TryDate(birth, out var date)) return (null, "The date of birth must look like 2009-05-14 or 5/14/2009.");
            if (date > today || date.Year < FirstBirthYear) return (null, "The date of birth is not valid.");
            draft.DateOfBirth = date;
        }

        if (row.Get(HighSchoolCode) is { Length: > 0 } code)
        {
            if (!schools.TryGetValue(code, out var schoolId)) return (null, $"No active high school has the DESE code {code}.");
            draft.HighSchoolId = schoolId;
        }

        if (row.Get(GraduationYear) is { Length: > 0 } year)
        {
            if (!int.TryParse(year, out var parsed) || parsed is < FirstGraduationYear or > LastGraduationYear) return (null, "The graduation year must be a four-digit year.");
            draft.GraduationYear = parsed;
        }

        if (row.Get(State) is { Length: > 0 } state)
        {
            draft.State = state.ToUpperInvariant();
            if (!UsStates.All.Contains(draft.State)) return (null, "The state must be a two-letter code such as MA.");
        }

        if (row.Get(PostalCode) is { Length: > 0 } postal)
        {
            // Spreadsheets drop the leading zeros of a number.
            if (postal.Length < PostalCodeLength && postal.All(char.IsAsciiDigit)) postal = postal.PadLeft(PostalCodeLength, '0');
            if (!PostalCodeFormat().IsMatch(postal)) return (null, ReferenceFieldRules.PostalCodeMessage);
            draft.PostalCode = postal;
        }

        if (row.Get(Email) is { Length: > 0 } email)
        {
            draft.Email = AccountRules.NormalizeEmail(email);
            if (!AccountRules.IsEmail(draft.Email, EmailMax)) return (null, "The email address is not valid.");
        }

        draft.Phone = AccountRules.NormalizePhone(row.Get(Phone));
        if (draft.Phone is { Length: > PhoneMax }) return (null, $"The phone number is longer than {PhoneMax} characters.");

        if (row.Get(Language) is { Length: > 0 } language)
        {
            draft.Language = language.ToLowerInvariant();
            if (!Languages.Contains(draft.Language)) return (null, $"The preferred language must be one of {string.Join(", ", Languages)}.");
        }

        return (draft, null);
    }

    private static string MissingForNew(Draft draft)
    {
        var missing = new List<string>();
        if (draft.FirstName is null) missing.Add("first name");
        if (draft.LastName is null) missing.Add("last name");
        if (draft.DateOfBirth is null) missing.Add("date of birth");
        if (draft.HighSchoolId is null) missing.Add("high school code");
        if (draft.GraduationYear is null) missing.Add("graduation year");
        if (draft.AddressLine1 is null) missing.Add("address line 1");
        if (draft.City is null) missing.Add("city");
        if (draft.State is null) missing.Add("state");
        if (draft.PostalCode is null) missing.Add("postal code");
        return string.Join(", ", missing);
    }

    private static void Apply(Student student, Draft draft)
    {
        student.FirstName = draft.FirstName ?? student.FirstName;
        student.MiddleName = draft.MiddleName ?? student.MiddleName;
        student.LastName = draft.LastName ?? student.LastName;
        student.Suffix = draft.Suffix ?? student.Suffix;
        student.PreferredName = draft.PreferredName ?? student.PreferredName;
        student.DateOfBirth = draft.DateOfBirth ?? student.DateOfBirth;
        student.HighSchoolId = draft.HighSchoolId ?? student.HighSchoolId;
        student.GraduationYear = draft.GraduationYear ?? student.GraduationYear;
        student.AddressLine1 = draft.AddressLine1 ?? student.AddressLine1;
        student.AddressLine2 = draft.AddressLine2 ?? student.AddressLine2;
        student.City = draft.City ?? student.City;
        student.State = draft.State ?? student.State;
        student.PostalCode = draft.PostalCode ?? student.PostalCode;
        student.Email = draft.Email ?? student.Email;
        student.MobilePhone = draft.Phone ?? student.MobilePhone;
        student.PreferredLanguage = draft.Language ?? student.PreferredLanguage;
        student.DeseRecordId = draft.DeseRecordId ?? student.DeseRecordId;
    }

    /// <summary>Ten digits; spreadsheets drop the leading zeros of a number, so shorter digit strings are padded.</summary>
    private static string? NormalizeSasid(string value)
    {
        if (value.Length is 0 || !value.All(char.IsAsciiDigit) || value.Length > SasidLength) return null;
        return value.PadLeft(SasidLength, '0');
    }

    private static ServiceResult<SpreadsheetImportResultDto> FileProblem(string message) =>
        ServiceResult<SpreadsheetImportResultDto>.ValidationFailed(new Dictionary<string, string[]> { ["file"] = [message] }, message);

    [GeneratedRegex(ReferenceFieldRules.PostalCodePattern, RegexOptions.CultureInvariant)]
    private static partial Regex PostalCodeFormat();

    private sealed class Draft
    {
        public string? FirstName { get; init; }
        public string? MiddleName { get; init; }
        public string? LastName { get; init; }
        public string? Suffix { get; init; }
        public string? PreferredName { get; init; }
        public DateOnly? DateOfBirth { get; set; }
        public Guid? HighSchoolId { get; set; }
        public int? GraduationYear { get; set; }
        public string? AddressLine1 { get; init; }
        public string? AddressLine2 { get; init; }
        public string? City { get; init; }
        public string? State { get; set; }
        public string? PostalCode { get; set; }
        public string? Email { get; set; }
        public string? Phone { get; set; }
        public string? Language { get; set; }
        public string? DeseRecordId { get; init; }
    }
}
