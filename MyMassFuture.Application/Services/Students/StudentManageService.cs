using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Application.Services.Students;

/// <inheritdoc cref="IStudentManageService"/>
public sealed class StudentManageService : IStudentManageService
{
    public const string AuditCreate = "Staff.CreateStudent";
    public const string AuditDelete = "Staff.DeleteStudent";

    private const string ReasonMessage = "Enter a reason of at least 10 characters.";
    private const string NoAdministrator = "Only a Program Administrator can add or delete a student.";
    private const string SasidExistsMessage = "A student with this SASID already exists.";
    private const string EmailExistsMessage = "Another student has this email address. Each student needs their own.";
    private const string LinkedMessage = "This record is linked to an account. Unlink it first.";
    private const string ClaimMessage = "This student has a claim. Withdraw the claim first.";

    private readonly IStudentRepository _students;
    private readonly IStudentRecordService _records;
    private readonly IInvitationRepository _invitations;
    private readonly IStudentImportRepository _import;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly IClock _clock;

    public StudentManageService(
        IStudentRepository students,
        IStudentRecordService records,
        IInvitationRepository invitations,
        IStudentImportRepository import,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IAuditContext auditContext,
        IClock clock)
    {
        _students = students;
        _records = records;
        _invitations = invitations;
        _import = import;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _clock = clock;
    }

    public async Task<ServiceResult<Student360Dto>> CreateAsync(CreateStudentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!ConsoleCaller.IsStaff(_currentUser))
        {
            return ServiceResult<Student360Dto>.NotFound();
        }

        if (!ConsoleCaller.IsAdministrator(_currentUser))
        {
            return ServiceResult<Student360Dto>.Forbidden(NoAdministrator);
        }

        if (!ReasonRules.IsValid(request.Reason))
        {
            return ServiceResult<Student360Dto>.Invalid(ErrorCodes.ReasonRequired, ReasonMessage);
        }

        var problems = Check(request, _clock.EasternToday);
        if (problems.Count > 0)
        {
            return ServiceResult<Student360Dto>.ValidationFailed(problems);
        }

        var sasid = request.Sasid.Trim();
        if ((await _invitations.FindStudentsBySasidAsync([sasid], cancellationToken)).Count > 0)
        {
            return ServiceResult<Student360Dto>.Conflict(LinkErrorCodes.StudentExists, SasidExistsMessage);
        }

        var email = Clean(request.Email) is { } address ? AccountRules.NormalizeEmail(address) : null;
        if (email is not null && (await _invitations.FindStudentEmailsAsync([email], cancellationToken)).Count > 0)
        {
            return ServiceResult<Student360Dto>.Conflict(LinkErrorCodes.StudentExists, EmailExistsMessage);
        }

        var schools = await _import.FindHighSchoolIdsAsync([request.HighSchoolCode.Trim()], cancellationToken);
        if (!schools.TryGetValue(request.HighSchoolCode.Trim(), out var highSchoolId))
        {
            return ServiceResult<Student360Dto>.ValidationFailed(
                new Dictionary<string, string[]> { ["highSchoolCode"] = [$"No active high school has the DESE code {request.HighSchoolCode.Trim()}."] });
        }

        var student = new Student
        {
            Id = Guid.NewGuid(),
            Sasid = sasid,
            FirstName = request.FirstName.Trim(),
            MiddleName = Clean(request.MiddleName),
            LastName = request.LastName.Trim(),
            Suffix = Clean(request.Suffix),
            PreferredName = Clean(request.PreferredName),
            DateOfBirth = request.DateOfBirth!.Value,
            HighSchoolId = highSchoolId,
            GraduationYear = request.GraduationYear!.Value,
            AddressLine1 = request.AddressLine1.Trim(),
            AddressLine2 = Clean(request.AddressLine2),
            City = request.City.Trim(),
            State = request.State.Trim().ToUpperInvariant(),
            PostalCode = request.PostalCode.Trim(),
            Email = email,
            MobilePhone = AccountRules.NormalizePhone(request.MobilePhone),
            PreferredLanguage = Clean(request.PreferredLanguage)?.ToLowerInvariant() ?? StudentManageLimits.Languages[0],
        };
        _import.Add(student);
        _auditContext.Reason = request.Reason.Trim();
        _auditContext.AddAction(AuditCreate, nameof(Student), student.Id);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var created = await _records.GetAsync(student.Id, cancellationToken);
        return created.Success ? ServiceResult<Student360Dto>.Ok(created.Data!, "The student is added.") : created;
    }

    public async Task<ServiceResult> DeleteAsync(Guid studentId, ReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!ConsoleCaller.IsStaff(_currentUser) || !await _students.ExistsAsync(studentId, cancellationToken))
        {
            return ServiceResult.NotFound();
        }

        if (!ConsoleCaller.IsAdministrator(_currentUser))
        {
            return ServiceResult.Forbidden(NoAdministrator);
        }

        if (!ReasonRules.IsValid(request.Reason))
        {
            return ServiceResult.Invalid(ErrorCodes.ReasonRequired, ReasonMessage);
        }

        var student = (await _students.FindAsync(studentId, cancellationToken))!;
        if (student.UserId is not null)
        {
            return ServiceResult.Conflict(LinkErrorCodes.StudentLinked, LinkedMessage);
        }

        if (await _students.HasActiveClaimAsync(studentId, cancellationToken))
        {
            return ServiceResult.Conflict(LinkErrorCodes.StudentHasClaim, ClaimMessage);
        }

        _students.RemoveWithOffers(student, await _students.FindOffersForUpdateAsync(studentId, cancellationToken));
        _auditContext.Reason = request.Reason.Trim();
        _auditContext.AddAction(AuditDelete, nameof(Student), student.Id);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult.Ok("The student is deleted.");
    }

    /// <summary>The record rules shared with Edit record, then the preferred language.</summary>
    private static Dictionary<string, string[]> Check(CreateStudentRequest request, DateOnly today)
    {
        var problems = StudentRecordRules.Check(request, request.DateOfBirth, request.State, today);
        if (Clean(request.PreferredLanguage) is { } language && !StudentManageLimits.Languages.Contains(language.ToLowerInvariant()))
        {
            StudentRecordRules.Add(problems, "preferredLanguage", $"The preferred language must be one of {string.Join(", ", StudentManageLimits.Languages)}.");
        }

        return problems;
    }

    private static string? Clean(string? value) => StudentRecordRules.Clean(value);
}
