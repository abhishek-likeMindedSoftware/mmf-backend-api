using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.OfferFiles;
using MyMassFuture.Application.Models.Profiles;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Application.Services.OfferFiles;
using MyMassFuture.Application.Services.Profiles;
using MyMassFuture.Application.Services.Records;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.OfferFiles;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.DTOs.Records;
using MyMassFuture.Shared.DTOs.Students;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Students;

/// <inheritdoc cref="IStudent360Service"/>
public sealed class Student360Service : IStudent360Service
{
    public const int HistoryPageSize = 50;
    public const int NotificationLogPageSize = 25;
    public const string AuditEditContact = "Staff.EditContact";
    public const string AuditEditRecord = "Staff.EditRecord";

    /// <summary>The bound fields Edit contact changes (StudentProfileTabDto.StaffEditableFields).</summary>
    public static readonly IReadOnlyList<string> StaffEditableFields =
    [
        nameof(Student.PreferredName), nameof(Student.Email), nameof(Student.MobilePhone), nameof(Student.SmsOptIn), nameof(Student.PreferredLanguage),
    ];

    private const string ReasonMessage = "Enter a reason of at least 10 characters.";

    private readonly IStudentRepository _students;
    private readonly IOfferFileRepository _offers;
    private readonly IProfileRepository _profiles;
    private readonly IReferenceRepository _reference;
    private readonly IRecordsRepository _records;
    private readonly IAccountRepository _accounts;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly IClock _clock;
    private readonly IGridService _grid;

    public Student360Service(
        IStudentRepository students,
        IOfferFileRepository offers,
        IProfileRepository profiles,
        IReferenceRepository reference,
        IRecordsRepository records,
        IAccountRepository accounts,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IAuditContext auditContext,
        IClock clock,
        IGridService grid)
    {
        _students = students;
        _offers = offers;
        _profiles = profiles;
        _reference = reference;
        _records = records;
        _accounts = accounts;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _clock = clock;
        _grid = grid;
    }

    public async Task<ServiceResult<StudentProfileTabDto>> GetProfileAsync(Guid studentId, CancellationToken cancellationToken)
    {
        var data = ConsoleCaller.IsStaff(_currentUser) ? await _profiles.GetStudentFormDataAsync(studentId, cancellationToken) : null;
        if (data is null)
        {
            return ServiceResult<StudentProfileTabDto>.NotFound();
        }

        var form = await BuildFormAsync(data, cancellationToken);
        return ServiceResult<StudentProfileTabDto>.Ok(ProfileTab(data.Student, data.HighSchoolCode, form));
    }

    public async Task<ServiceResult<GridResult<ConsoleOfferRowDto>>> GetOffersAsync(Guid studentId, GridQuery query, CancellationToken cancellationToken) =>
        await VisibleAsync(studentId, cancellationToken)
            ? await _grid.PageAsync(OfferFileGrids.Offers, OffersOf(studentId), query, cancellationToken)
            : ServiceResult<GridResult<ConsoleOfferRowDto>>.NotFound();

    public async Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetOfferValuesAsync(Guid studentId, GridValuesQuery query, CancellationToken cancellationToken) =>
        await VisibleAsync(studentId, cancellationToken)
            ? await _grid.ValuesAsync(OfferFileGrids.Offers, OffersOf(studentId), query, cancellationToken)
            : ServiceResult<IReadOnlyList<ColumnValueDto>>.NotFound();

    public async Task<ServiceResult<GridFile>> ExportOffersAsync(Guid studentId, GridExportQuery query, CancellationToken cancellationToken) =>
        await VisibleAsync(studentId, cancellationToken)
            ? await _grid.ExportAsync(OfferFileGrids.Offers, OffersOf(studentId), query, cancellationToken)
            : ServiceResult<GridFile>.NotFound();

    public async Task<ServiceResult<IReadOnlyList<ConsoleClaimRowDto>>> GetClaimsAsync(Guid studentId, CancellationToken cancellationToken) =>
        await VisibleAsync(studentId, cancellationToken)
            ? ServiceResult<IReadOnlyList<ConsoleClaimRowDto>>.Ok(await _students.GetClaimsAsync(studentId, cancellationToken))
            : ServiceResult<IReadOnlyList<ConsoleClaimRowDto>>.NotFound();

    public async Task<ServiceResult<IReadOnlyList<ConsoleGuardianAccessDto>>> GetGuardiansAsync(Guid studentId, CancellationToken cancellationToken)
    {
        if (!await VisibleAsync(studentId, cancellationToken))
        {
            return ServiceResult<IReadOnlyList<ConsoleGuardianAccessDto>>.NotFound();
        }

        var rows = await _students.GetGuardianAccessesAsync(studentId, cancellationToken);
        if (rows.Count == 0)
        {
            return ServiceResult<IReadOnlyList<ConsoleGuardianAccessDto>>.Ok(rows);
        }

        // The relationship is stored as a lookup code; staff read its label (an inactive code shows as stored).
        var relationships = (await _reference.GetChoiceCategoriesAsync(cancellationToken))
            .FirstOrDefault(c => c.Code == LookupCategories.Relationship)?.Choices ?? [];
        var labels = relationships.ToDictionary(c => c.Code, c => c.Label, StringComparer.Ordinal);
        IReadOnlyList<ConsoleGuardianAccessDto> labelled = rows
            .Select(r => labels.TryGetValue(r.Relationship, out var label) ? Relabel(r, label) : r)
            .ToList();
        return ServiceResult<IReadOnlyList<ConsoleGuardianAccessDto>>.Ok(labelled);
    }

    public async Task<ServiceResult<StudentTasksDocumentsTabDto>> GetTasksDocumentsAsync(Guid studentId, CancellationToken cancellationToken)
    {
        if (!await VisibleAsync(studentId, cancellationToken))
        {
            return ServiceResult<StudentTasksDocumentsTabDto>.NotFound();
        }

        var today = _clock.EasternToday;
        var tasks = await _records.GetTasksAsync(studentId, cancellationToken);
        var documents = await _records.GetDocumentsAsync(studentId, cancellationToken);
        var requests = await _records.GetDocumentRequestRowsAsync(studentId, cancellationToken);
        var canReview = ConsoleCaller.IsStaffOperator(_currentUser);
        return ServiceResult<StudentTasksDocumentsTabDto>.Ok(new StudentTasksDocumentsTabDto(
            TaskService.Sort(tasks).Select(t => TaskService.ToDto(t, today)).ToList(),
            documents.Select(d => RecordMapper.Document(d, d.DocumentRequest?.Status == DocumentRequestStatus.Accepted)).ToList(),
            requests.Select(r => ConsoleDocumentService.ToDto(r, canReview)).ToList()));
    }

    public async Task<ServiceResult<IReadOnlyList<ConsoleThreadDto>>> GetMessagesAsync(Guid studentId, CancellationToken cancellationToken)
    {
        if (!await VisibleAsync(studentId, cancellationToken))
        {
            return ServiceResult<IReadOnlyList<ConsoleThreadDto>>.NotFound();
        }

        var threads = await _records.GetThreadsForStaffAsync(institutionScope: null, studentId, cancellationToken);
        return ServiceResult<IReadOnlyList<ConsoleThreadDto>>.Ok(threads.Select(ConsoleMessageService.Full).ToList());
    }

    public async Task<ServiceResult<Paged<AuditEntryDto>>> GetHistoryAsync(Guid studentId, int page, CancellationToken cancellationToken) =>
        await VisibleAsync(studentId, cancellationToken)
            ? ServiceResult<Paged<AuditEntryDto>>.Ok(await _students.GetHistoryAsync(studentId, Math.Max(page, 1), HistoryPageSize, cancellationToken))
            : ServiceResult<Paged<AuditEntryDto>>.NotFound();

    public async Task<ServiceResult<Paged<NotificationLogEntryDto>>> GetNotificationLogAsync(Guid studentId, int page, CancellationToken cancellationToken) =>
        await VisibleAsync(studentId, cancellationToken)
            ? ServiceResult<Paged<NotificationLogEntryDto>>.Ok(
                await _students.GetNotificationLogAsync(studentId, Math.Max(page, 1), NotificationLogPageSize, cancellationToken))
            : ServiceResult<Paged<NotificationLogEntryDto>>.NotFound();

    public async Task<ServiceResult<NotificationLogDetailDto>> GetNotificationLogEntryAsync(Guid studentId, Guid logId, CancellationToken cancellationToken)
    {
        if (!await VisibleAsync(studentId, cancellationToken))
        {
            return ServiceResult<NotificationLogDetailDto>.NotFound();
        }

        var entry = await _students.GetNotificationLogEntryAsync(studentId, logId, cancellationToken);
        return entry is null ? ServiceResult<NotificationLogDetailDto>.NotFound() : ServiceResult<NotificationLogDetailDto>.Ok(entry);
    }

    public async Task<ServiceResult<StudentProfileTabDto>> UpdateContactAsync(Guid studentId, UpdateStudentContactRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var data = ConsoleCaller.IsStaff(_currentUser) ? await _profiles.GetStudentFormDataAsync(studentId, cancellationToken) : null;
        if (data is null)
        {
            return ServiceResult<StudentProfileTabDto>.NotFound();
        }

        if (!ConsoleCaller.IsStaffOperator(_currentUser))
        {
            return ServiceResult<StudentProfileTabDto>.Forbidden();
        }

        if (!ReasonRules.IsValid(request.Reason))
        {
            return ServiceResult<StudentProfileTabDto>.Invalid(ErrorCodes.ReasonRequired, ReasonMessage);
        }

        var categories = await _reference.GetChoiceCategoriesAsync(cancellationToken);
        var language = request.PreferredLanguage.Trim().ToLowerInvariant();
        var languages = categories.FirstOrDefault(c => c.Code == LookupCategories.Language)?.Choices ?? [];
        if (!languages.Any(c => c.Code == language))
        {
            return ServiceResult<StudentProfileTabDto>.ValidationFailed(
                new Dictionary<string, string[]> { ["preferredLanguage"] = ["Choose a language from the list."] });
        }

        var student = (await _students.FindAsync(studentId, cancellationToken))!;
        student.PreferredName = Clean(request.PreferredName);
        await StudentAccountName.SyncAsync(student, _accounts, cancellationToken);
        student.Email = Clean(request.Email);
        student.MobilePhone = Clean(request.MobilePhone);
        student.SmsOptIn = request.SmsOptIn && student.MobilePhone is not null;
        student.PreferredLanguage = language;

        // Completeness counts the contact questions, so it is worked out again on the changed record (03-business-rules.md section 2).
        var changed = new StudentFormData { Student = student, HighSchoolName = data.HighSchoolName, Answers = data.Answers, Entries = data.Entries };
        var form = await BuildFormAsync(changed, cancellationToken, categories);
        if (form is not null)
        {
            student.ProfileCompletenessPercent = form.CompletenessPercent;
        }

        _auditContext.Reason = request.Reason.Trim();
        _auditContext.AddAction(AuditEditContact, nameof(Student), student.Id);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<StudentProfileTabDto>.Ok(ProfileTab(student, data.HighSchoolCode, form));
    }

    public async Task<ServiceResult<StudentProfileTabDto>> UpdateRecordAsync(Guid studentId, UpdateStudentRecordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var data = ConsoleCaller.IsStaff(_currentUser) ? await _profiles.GetStudentFormDataAsync(studentId, cancellationToken) : null;
        if (data is null)
        {
            return ServiceResult<StudentProfileTabDto>.NotFound();
        }

        if (!ConsoleCaller.IsStaffOperator(_currentUser))
        {
            return ServiceResult<StudentProfileTabDto>.Forbidden();
        }

        if (!ReasonRules.IsValid(request.Reason))
        {
            return ServiceResult<StudentProfileTabDto>.Invalid(ErrorCodes.ReasonRequired, ReasonMessage);
        }

        var problems = StudentRecordRules.Check(request, request.DateOfBirth, request.State, _clock.EasternToday);
        if (problems.Count > 0)
        {
            return ServiceResult<StudentProfileTabDto>.ValidationFailed(problems);
        }

        // The current school is kept even when it has since been made inactive; a different school must be active.
        var code = request.HighSchoolCode.Trim();
        var keepSchool = string.Equals(code, data.HighSchoolCode, StringComparison.OrdinalIgnoreCase);
        var school = keepSchool ? new HighSchoolRef(data.Student.HighSchoolId, data.HighSchoolName) : await _reference.FindActiveHighSchoolAsync(code, cancellationToken);
        if (school is null)
        {
            return ServiceResult<StudentProfileTabDto>.ValidationFailed(
                new Dictionary<string, string[]> { ["highSchoolCode"] = [$"No active high school has the DESE code {code}."] });
        }

        var student = (await _students.FindAsync(studentId, cancellationToken))!;
        student.FirstName = request.FirstName.Trim();
        student.MiddleName = Clean(request.MiddleName);
        student.LastName = request.LastName.Trim();
        student.Suffix = Clean(request.Suffix);
        student.DateOfBirth = request.DateOfBirth!.Value;
        student.HighSchoolId = school.Id;
        student.GraduationYear = request.GraduationYear!.Value;
        student.MiddleSchoolName = Clean(request.MiddleSchoolName);
        student.AddressLine1 = request.AddressLine1.Trim();
        student.AddressLine2 = Clean(request.AddressLine2);
        student.City = request.City.Trim();
        student.State = request.State.Trim().ToUpperInvariant();
        student.PostalCode = request.PostalCode.Trim();
        await StudentAccountName.SyncAsync(student, _accounts, cancellationToken);

        // Completeness counts the bound record questions too, so it is worked out again on the changed record.
        var schoolCode = keepSchool ? data.HighSchoolCode : code;
        var changed = new StudentFormData
        {
            Student = student, HighSchoolName = school.Name, HighSchoolCode = schoolCode, Answers = data.Answers, Entries = data.Entries,
        };
        var form = await BuildFormAsync(changed, cancellationToken);
        if (form is not null)
        {
            student.ProfileCompletenessPercent = form.CompletenessPercent;
        }

        _auditContext.Reason = request.Reason.Trim();
        _auditContext.AddAction(AuditEditRecord, nameof(Student), student.Id);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<StudentProfileTabDto>.Ok(ProfileTab(student, schoolCode, form), "The record is saved.");
    }

    /// <summary>The student's resolved profile form for DHE staff (Hidden and DHE-only questions included); null when no template is published.</summary>
    private async Task<ProfileFormDto?> BuildFormAsync(
        StudentFormData data, CancellationToken cancellationToken, IReadOnlyList<ChoiceCategoryView>? categories = null)
    {
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        var template = index.ResolveProfile(ProfileAudience.Student, await _reference.FindCurrentTermIdAsync(cancellationToken));
        if (template is null)
        {
            return null;
        }

        categories ??= await _reference.GetChoiceCategoriesAsync(cancellationToken);
        return ProfileFormBuilder.Build(
            index, template, data, categories, ProfileFormBuilder.English, _clock.EasternToday,
            new ProfileFormOptions(HideDheOnly: false, IncludeHidden: true));
    }

    private static StudentProfileTabDto ProfileTab(Student student, string highSchoolCode, ProfileFormDto? form) => new()
    {
        Sasid = student.Sasid,
        Form = form,
        StaffEditableFields = StaffEditableFields,
        Contact = new StudentContactDto(student.PreferredName, student.Email, student.MobilePhone, student.SmsOptIn, student.PreferredLanguage),
        Record = new StudentRecordDto(
            student.FirstName, student.MiddleName, student.LastName, student.Suffix, student.DateOfBirth, highSchoolCode, student.GraduationYear),
        Dese = new StudentDeseFactsDto(
            student.AddressLine1, student.AddressLine2, student.City, student.State, student.PostalCode, student.MiddleSchoolName),
    };

    private static ConsoleGuardianAccessDto Relabel(ConsoleGuardianAccessDto row, string label) => new()
    {
        Id = row.Id,
        GuardianName = row.GuardianName,
        InviteEmail = row.InviteEmail,
        Relationship = label,
        Status = row.Status,
        CanSeeOffers = row.CanSeeOffers,
        CanSeeClaimStatus = row.CanSeeClaimStatus,
        CanGetReminders = row.CanGetReminders,
        InvitedAt = row.InvitedAt,
        AcceptedAt = row.AcceptedAt,
        RevokedAt = row.RevokedAt,
        ExpiresAt = row.ExpiresAt,
        LastOpenedAt = row.LastOpenedAt,
        ConsentRequests = row.ConsentRequests,
        Details = row.Details,
    };

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private async Task<bool> VisibleAsync(Guid studentId, CancellationToken cancellationToken) =>
        ConsoleCaller.IsStaff(_currentUser) && await _students.ExistsAsync(studentId, cancellationToken);

    private IQueryable<ConsoleOfferGridSource> OffersOf(Guid studentId) =>
        _offers.OfferGridRows().Where(o => o.StudentId == studentId);
}
