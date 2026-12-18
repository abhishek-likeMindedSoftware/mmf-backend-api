using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Students;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Students;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Students;

/// <inheritdoc cref="ICorrectionService"/>
public sealed class CorrectionService : ICorrectionService
{
    public const string AuditApprove = "Staff.ApproveCorrection";
    public const string AuditReject = "Staff.RejectCorrection";

    public const string ActionApprove = "Approve";
    public const string ActionReject = "Reject";

    /// <summary>The portal page the correction notices open.</summary>
    public const string PortalProfileRoute = "/portal/profile";

    private const string NoOperator = "Only a Program Administrator or Operations Analyst can do this.";
    private const string AlreadyResolved = "This request is already resolved.";

    /// <summary>
    /// The Profile corrections grid. <c>q</c> searches the student's name and SASID, the field and the requested value. Opens
    /// oldest first, so the longest waiting request is on top (index IX_ProfileChangeRequests_Status_CreatedAt serves the Open view).
    /// </summary>
    public static readonly GridDefinition<CorrectionGridSource, CorrectionDto> Grid =
        new GridDefinition<CorrectionGridSource, CorrectionDto>("corrections", c => c.Id, c => ToDto(c, canResolve: true))
            .Field("student.lastName", "Last name", c => c.StudentLastName)
            .Field("student.firstName", "First name", c => c.StudentFirstName)
            .Field("student.sasidLast4", "SASID (last 4)", c => c.SasidLast4)
            .Field("fieldName", "Field", c => c.FieldName)
            .Field("currentValue", "Current value", c => c.CurrentValue)
            .Field("requestedValue", "Requested value", c => c.RequestedValue)
            .Field("reason", "Reason", c => c.Reason)
            .Field("hasDocument", "Document", c => c.HasDocument)
            .Field("status", "Status", c => c.Status)
            .Field("submittedAt", "Submitted", c => c.SubmittedAt)
            .Field("reviewedBy", "Reviewed by", c => c.ReviewedBy)
            .Field("reviewedAt", "Reviewed", c => c.ReviewedAt)
            .Field("workItemNumber", "Work item", c => c.WorkItemNumber)
            .Search(c => c.StudentLastName, c => c.StudentFirstName, c => c.StudentPreferredName, c => c.Sasid, c => c.FieldName, c => c.RequestedValue)
            .SortBy("submittedAt");

    private readonly ICorrectionRepository _corrections;
    private readonly IStudentRepository _students;
    private readonly IRecordsRepository _records;
    private readonly IAccountRepository _accounts;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly IClock _clock;
    private readonly IGridService _grid;
    private readonly IGridQueryExecutor _query;

    public CorrectionService(
        ICorrectionRepository corrections,
        IStudentRepository students,
        IRecordsRepository records,
        IAccountRepository accounts,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IAuditContext auditContext,
        IClock clock,
        IGridService grid,
        IGridQueryExecutor query)
    {
        _corrections = corrections;
        _students = students;
        _records = records;
        _accounts = accounts;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _clock = clock;
        _grid = grid;
        _query = query;
    }

    public Task<ServiceResult<GridResult<CorrectionDto>>> GetPageAsync(GridQuery query, CancellationToken cancellationToken) =>
        ConsoleCaller.IsStaffOperator(_currentUser)
            ? _grid.PageAsync(Grid, _corrections.GridRows(), query, cancellationToken)
            : Task.FromResult(ServiceResult<GridResult<CorrectionDto>>.NotFound());

    public Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync(GridValuesQuery query, CancellationToken cancellationToken) =>
        ConsoleCaller.IsStaffOperator(_currentUser)
            ? _grid.ValuesAsync(Grid, _corrections.GridRows(), query, cancellationToken)
            : Task.FromResult(ServiceResult<IReadOnlyList<ColumnValueDto>>.NotFound());

    public Task<ServiceResult<GridFile>> ExportAsync(GridExportQuery query, CancellationToken cancellationToken) =>
        ConsoleCaller.IsStaffOperator(_currentUser)
            ? _grid.ExportAsync(Grid, _corrections.GridRows(), query, cancellationToken)
            : Task.FromResult(ServiceResult<GridFile>.NotFound());

    public async Task<ServiceResult<IReadOnlyList<CorrectionDto>>> GetForStudentAsync(Guid studentId, CancellationToken cancellationToken)
    {
        if (!ConsoleCaller.IsStaff(_currentUser) || !await _students.ExistsAsync(studentId, cancellationToken))
        {
            return ServiceResult<IReadOnlyList<CorrectionDto>>.NotFound();
        }

        var rows = await _query.ToListAsync(
            _corrections.GridRows().Where(c => c.StudentId == studentId).OrderByDescending(c => c.SubmittedAt), cancellationToken);
        var canResolve = ConsoleCaller.IsStaffOperator(_currentUser);
        return ServiceResult<IReadOnlyList<CorrectionDto>>.Ok(rows.Select(r => ToDto(r, canResolve)).ToList());
    }

    public Task<ServiceResult<CorrectionDto>> ApproveAsync(Guid id, ResolveCorrectionRequest request, CancellationToken cancellationToken) =>
        ResolveAsync(id, request, approve: true, cancellationToken);

    public Task<ServiceResult<CorrectionDto>> RejectAsync(Guid id, ResolveCorrectionRequest request, CancellationToken cancellationToken) =>
        ResolveAsync(id, request, approve: false, cancellationToken);

    /// <summary>The correction as staff see it; Approve and Reject are open while the request is open and the caller may resolve it.</summary>
    public static CorrectionDto ToDto(CorrectionGridSource c, bool canResolve)
    {
        ArgumentNullException.ThrowIfNull(c);
        var open = IsOpen(c.Status);
        var allowed = canResolve && open;
        var reason = !canResolve ? NoOperator : open ? null : AlreadyResolved;
        return new CorrectionDto
        {
            Id = c.Id,
            Student = new StudentRef(
                c.StudentId, $"{c.StudentPreferredName ?? c.StudentFirstName} {c.StudentLastName}", c.StudentLastName, c.StudentFirstName, c.SasidLast4),
            FieldName = c.FieldName,
            FieldLabel = StudentCorrections.Label(c.FieldName),
            CurrentValue = c.CurrentValue,
            RequestedValue = c.RequestedValue,
            Reason = c.Reason,
            SupportingDocument = c.SupportingDocumentId is { } documentId ? new CorrectionDocumentDto(documentId, c.SupportingDocumentName ?? string.Empty) : null,
            Status = c.Status,
            SubmittedAt = c.SubmittedAt,
            ReviewedBy = c.ReviewedBy,
            ReviewedAt = c.ReviewedAt,
            ResolutionNote = c.ResolutionNote,
            WorkItemNumber = c.WorkItemNumber,
            WorkItemId = c.WorkItemId,
            Actions = [new(ActionApprove, allowed, reason), new(ActionReject, allowed, reason)],
        };
    }

    public static bool IsOpen(ChangeRequestStatus status) => status is ChangeRequestStatus.Submitted or ChangeRequestStatus.InReview;

    private async Task<ServiceResult<CorrectionDto>> ResolveAsync(Guid id, ResolveCorrectionRequest request, bool approve, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!ConsoleCaller.IsStaff(_currentUser))
        {
            return ServiceResult<CorrectionDto>.NotFound();
        }

        var correction = await _corrections.FindAsync(id, cancellationToken);
        if (correction is null)
        {
            return ServiceResult<CorrectionDto>.NotFound();
        }

        if (!ConsoleCaller.IsStaffOperator(_currentUser))
        {
            return ServiceResult<CorrectionDto>.Forbidden(NoOperator);
        }

        if (!IsOpen(correction.Status))
        {
            return ServiceResult<CorrectionDto>.Conflict(CorrectionErrorCodes.AlreadyResolved, AlreadyResolved);
        }

        if (!ReasonRules.IsValid(request.ResolutionNote))
        {
            return ServiceResult<CorrectionDto>.Invalid(
                ErrorCodes.NoteRequired, $"Enter a resolution note of {ReasonRules.MinLength} to {ReasonRules.MaxLength} characters.");
        }

        var note = request.ResolutionNote.Trim();
        var student = correction.Student;
        var words = StudentCorrections.Words(correction.FieldName);
        if (approve)
        {
            var highSchoolId = correction.FieldName == StudentCorrections.HighSchool
                ? await _corrections.FindActiveHighSchoolIdAsync(correction.RequestedValue, cancellationToken)
                : null;
            if (StudentCorrections.Apply(student, correction.FieldName, correction.RequestedValue, highSchoolId, _clock.EasternToday) is { } problem)
            {
                return ServiceResult<CorrectionDto>.Invalid(CorrectionErrorCodes.ValueInvalid, problem);
            }

            // The sign-in account carries the legal first and last name too.
            if (correction.FieldName is StudentCorrections.FirstName or StudentCorrections.LastName)
            {
                await StudentAccountName.SyncAsync(student, _accounts, cancellationToken);
            }
        }

        var now = _clock.UtcNow;
        var reviewer = _currentUser.UserName ?? _currentUser.ActorId;
        correction.Status = approve ? ChangeRequestStatus.Approved : ChangeRequestStatus.Rejected;
        correction.ResolutionNote = note;
        correction.ReviewedAt = now;
        correction.ReviewedByUserName = reviewer;

        if (correction.WorkQueueItem is { Status: not WorkItemStatus.Resolved } item)
        {
            item.Status = WorkItemStatus.Resolved;
            item.ResolutionNote = $"{(approve ? "Correction approved" : "Correction rejected")}: {note}";
            item.ResolvedAt = now;
            item.ResolvedByUserName = reviewer;
            item.AssignedToId ??= _currentUser.UserId;
        }

        var (title, body) = approve
            ? ("Your correction was approved", $"DHE updated your {words} on your record.")
            : ("Your correction was not made", $"DHE did not change your {words}: {note}");
        _records.AddNotification(new Notification
        {
            StudentId = student.Id,
            Type = NotificationType.Profile,
            Channel = NotificationChannel.InApp,
            Title = title,
            Body = body,
            LinkUrl = PortalProfileRoute,
            Status = NotificationStatus.Sent,
            SentAt = now,
        });
        _records.AddEvent(new ClaimEvent
        {
            StudentId = student.Id,
            EventType = ClaimEventType.ProfileUpdated,
            Summary = approve ? $"DHE corrected your {words}." : $"DHE reviewed your request to correct your {words} and did not change it.",
            ActorType = ActorType.Staff,
            OccurredAt = now,
        });

        // The DbContext audits the changed record fields; the note is the reason on every row of this save.
        _auditContext.Reason = note;
        _auditContext.AddAction(approve ? AuditApprove : AuditReject, nameof(ProfileChangeRequest), correction.Id, correction.FieldName);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var row = (await _query.ToListAsync(_corrections.GridRows().Where(c => c.Id == id), cancellationToken)).Single();
        return ServiceResult<CorrectionDto>.Ok(
            ToDto(row, canResolve: true), approve ? "The correction is approved and the record is updated." : "The correction is rejected.");
    }
}
