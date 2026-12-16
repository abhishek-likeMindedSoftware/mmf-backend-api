using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.WorkItems;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Application.Services.OfferFiles;
using MyMassFuture.Application.Services.Students;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Students;
using MyMassFuture.Shared.DTOs.WorkItems;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.WorkItems;

/// <inheritdoc cref="IWorkItemService"/>
public sealed class WorkItemService : IWorkItemService
{
    public const int HistoryMax = 100;
    public const int AttemptsMax = 50;
    public const int AssignMax = 200;

    public const string ActionAssignToMe = "AssignToMe";
    public const string ActionResolve = "Resolve";
    public const string ActionUnlock = "Unlock";
    public const string ActionLink = "LinkToStudent";
    public const string ActionSearchStudents = "SearchStudents";
    public const string ActionFix = "Fix";
    public const string ActionApproveCorrection = "ApproveCorrection";
    public const string ActionRejectCorrection = "RejectCorrection";

    private const string ResolvedReason = "The item is resolved.";
    private const int SasidSuffixLength = 4;

    /// <summary>
    /// The Work queue grid. <c>q</c> searches the number, the student's name and the summary. Opens by due date, then number
    /// (index IX_WorkQueueItems_Status_Type_DueDate serves the Open view).
    /// </summary>
    public static readonly GridDefinition<WorkItemGridSource, WorkItemRowDto> Grid =
        new GridDefinition<WorkItemGridSource, WorkItemRowDto>("work-items", w => w.Id, ToRow)
            .Field("number", "Item", w => w.Number)
            .Field("type", "Type", w => w.Type)
            .Field("priority", "Priority", w => w.Priority)
            .Field("status", "Status", w => w.Status)
            .Field("student.lastName", "Student", w => w.StudentName)
            .Field("student.sasidLast4", "SASID (last 4)", w => w.SasidLast4)
            .Field("summary", "Summary", w => w.Summary)
            .Field("assignedTo.userId", "Assigned to (id)", w => w.AssignedToId)
            .Field("assignedTo.displayName", "Assigned to", w => w.AssignedToName)
            .Field("dueDate", "Due", w => w.DueDate)
            .Field("isOverdue", "Overdue", w => w.IsOverdue)
            .Field("createdAt", "Created", w => w.CreatedAt)
            .Field("resolvedAt", "Resolved", w => w.ResolvedAt)
            .Search(w => w.Number, w => w.StudentLastName, w => w.StudentFirstName, w => w.StudentPreferredName, w => w.Summary)
            .SortBy("dueDate")
            .SortBy("number");

    private readonly IWorkItemRepository _items;
    private readonly IStudentRepository _students;
    private readonly ILinkingRepository _linking;
    private readonly IOfferFileRepository _offerFiles;
    private readonly ICorrectionRepository _corrections;
    private readonly IAccountRepository _accounts;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IGridService _grid;
    private readonly IGridQueryExecutor _query;

    public WorkItemService(
        IWorkItemRepository items,
        IStudentRepository students,
        ILinkingRepository linking,
        IOfferFileRepository offerFiles,
        ICorrectionRepository corrections,
        IAccountRepository accounts,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IClock clock,
        IGridService grid,
        IGridQueryExecutor query)
    {
        _items = items;
        _students = students;
        _linking = linking;
        _offerFiles = offerFiles;
        _corrections = corrections;
        _accounts = accounts;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
        _grid = grid;
        _query = query;
    }

    public Task<ServiceResult<GridResult<WorkItemRowDto>>> GetPageAsync(GridQuery query, CancellationToken cancellationToken) =>
        Allowed() ? _grid.PageAsync(Grid, Rows(), query, cancellationToken) : Task.FromResult(ServiceResult<GridResult<WorkItemRowDto>>.Forbidden());

    public Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync(GridValuesQuery query, CancellationToken cancellationToken) =>
        Allowed() ? _grid.ValuesAsync(Grid, Rows(), query, cancellationToken) : Task.FromResult(ServiceResult<IReadOnlyList<ColumnValueDto>>.Forbidden());

    public Task<ServiceResult<GridFile>> ExportAsync(GridExportQuery query, CancellationToken cancellationToken) =>
        Allowed() ? _grid.ExportAsync(Grid, Rows(), query, cancellationToken) : Task.FromResult(ServiceResult<GridFile>.Forbidden());

    public async Task<ServiceResult<WorkItemCountsDto>> GetCountsAsync(CancellationToken cancellationToken)
    {
        if (!Allowed())
        {
            return ServiceResult<WorkItemCountsDto>.Forbidden();
        }

        var counts = await _items.GetOpenCountsAsync(_currentUser.UserId, _clock.EasternToday, cancellationToken);
        return ServiceResult<WorkItemCountsDto>.Ok(new WorkItemCountsDto(counts.AllOpen, counts.ByType, counts.AssignedToMe, counts.Overdue));
    }

    public async Task<ServiceResult<WorkItemDetailDto>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Allowed() ? await DetailAsync(id, cancellationToken) : ServiceResult<WorkItemDetailDto>.NotFound();

    public async Task<ServiceResult<IReadOnlyList<WorkItemRowDto>>> AssignAsync(AssignWorkItemsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Allowed() || _currentUser.UserId is not { } callerId)
        {
            return ServiceResult<IReadOnlyList<WorkItemRowDto>>.Forbidden();
        }

        var ids = (request.Ids ?? []).Distinct().ToList();
        if (ids.Count is 0 or > AssignMax)
        {
            return ServiceResult<IReadOnlyList<WorkItemRowDto>>.ValidationFailed(
                new Dictionary<string, string[]> { ["ids"] = [$"Choose between 1 and {AssignMax} items."] });
        }

        var assignee = request.AssignToUserId ?? callerId;
        if (!await _accounts.IsActiveInRolesAsync(assignee, RoleConstants.StaffOperatorRoles, cancellationToken))
        {
            return ServiceResult<IReadOnlyList<WorkItemRowDto>>.Invalid(
                WorkItemErrorCodes.UserNotAssignable, "Work items can be assigned only to active Program Administrators and Operations Analysts.");
        }

        var items = await _items.FindManyAsync(ids, cancellationToken);
        if (items.Count != ids.Count)
        {
            return ServiceResult<IReadOnlyList<WorkItemRowDto>>.NotFound();
        }

        if (items.Any(i => i.Status == WorkItemStatus.Resolved))
        {
            return ServiceResult<IReadOnlyList<WorkItemRowDto>>.Conflict(WorkItemErrorCodes.Resolved, "Resolved items cannot be assigned.");
        }

        foreach (var item in items)
        {
            item.AssignedToId = assignee;
            if (item.Status == WorkItemStatus.New)
            {
                item.Status = WorkItemStatus.InProgress;
            }
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        var rows = await _query.ToListAsync(Rows().Where(r => ids.Contains(r.Id)).OrderBy(r => r.Number), cancellationToken);
        return ServiceResult<IReadOnlyList<WorkItemRowDto>>.Ok(rows.Select(ToRow).ToList(), items.Count == 1 ? "The item is assigned." : $"{items.Count} items are assigned.");
    }

    public async Task<ServiceResult<WorkItemDetailDto>> ResolveAsync(Guid id, ResolveWorkItemRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Allowed())
        {
            return ServiceResult<WorkItemDetailDto>.NotFound();
        }

        var item = await _items.FindAsync(id, cancellationToken);
        if (item is null)
        {
            return ServiceResult<WorkItemDetailDto>.NotFound();
        }

        if (item.Status == WorkItemStatus.Resolved)
        {
            return ServiceResult<WorkItemDetailDto>.Conflict(WorkItemErrorCodes.Resolved, "This item is already resolved.");
        }

        if (!ReasonRules.IsValid(request.Note))
        {
            return ServiceResult<WorkItemDetailDto>.Invalid(ErrorCodes.NoteRequired, $"Enter a resolution note of at least {ReasonRules.MinLength} characters.");
        }

        item.Status = WorkItemStatus.Resolved;
        item.ResolutionNote = request.Note.Trim();
        item.ResolvedAt = _clock.UtcNow;
        item.ResolvedByUserName = _currentUser.UserName ?? _currentUser.ActorId;
        item.AssignedToId ??= _currentUser.UserId;
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await DetailAsync(id, cancellationToken);
    }

    private async Task<ServiceResult<WorkItemDetailDto>> DetailAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = (await _query.ToListAsync(Rows().Where(r => r.Id == id), cancellationToken)).FirstOrDefault();
        if (row is null)
        {
            return ServiceResult<WorkItemDetailDto>.NotFound();
        }

        var related = await RelatedAsync(row, cancellationToken);
        var card = row.StudentId is { } studentId ? await _students.GetCardAsync(studentId, cancellationToken) : null;
        var basics = ToRow(row);
        return ServiceResult<WorkItemDetailDto>.Ok(new WorkItemDetailDto
        {
            Id = basics.Id,
            Number = basics.Number,
            Type = basics.Type,
            Priority = basics.Priority,
            Status = basics.Status,
            Student = basics.Student,
            Summary = basics.Summary,
            AssignedTo = basics.AssignedTo,
            DueDate = basics.DueDate,
            IsOverdue = basics.IsOverdue,
            CreatedAt = basics.CreatedAt,
            Related = related.Dto,
            StudentSummary = card is null ? null : new StudentSummaryDto
            {
                Id = card.Id,
                DisplayName = $"{card.PreferredName ?? card.FirstName} {card.LastName}",
                SasidLast4 = Last4(card.Sasid),
                HighSchool = card.HighSchool,
                ClassYear = card.ClassYear,
                LinkStatus = card.LinkStatus,
                IsUnder18 = StudentAge.IsUnder18(card.DateOfBirth, _clock.EasternToday),
                OfferCount = card.OfferCount,
                Claim = card.ClaimNumber is not null && card.ClaimStatus is { } claimStatus ? new StudentClaimDto(card.ClaimNumber, claimStatus) : null,
            },
            History = await _items.GetHistoryAsync(id, HistoryMax, cancellationToken),
            ResolutionNote = row.ResolutionNote,
            ResolvedAt = row.ResolvedAt,
            ResolvedBy = row.ResolvedBy,
            Actions = ActionsFor(row, card?.LinkStatus, related.Fixable, (related.Dto as CorrectionRelatedDto)?.Correction),
        });
    }

    private async Task<(WorkItemRelatedDto? Dto, bool? Fixable)> RelatedAsync(WorkItemGridSource row, CancellationToken cancellationToken)
    {
        if (row.RelatedEntityId is not { } relatedId)
        {
            return (null, null);
        }

        switch (row.RelatedEntityName)
        {
            case WorkItemFactory.LinkAttemptEntity:
                return (new LinkAttemptsRelatedDto(await _linking.GetAccountAttemptsAsync(relatedId, AttemptsMax, cancellationToken)), null);
            case WorkItemFactory.OfferFileRecordEntity:
                var record = await _offerFiles.GetRecordRowAsync(relatedId, cancellationToken);
                var file = record is null ? null : await _offerFiles.GetRowAsync(record.OfferFileId, cancellationToken);
                if (record is null || file is null)
                {
                    return (null, null);
                }

                var fixable = file.Status == OfferFileStatus.Validated
                    && (OfferFileValidator.IsFailed(record.Status) || record.Status == RecordStatus.Fixed);
                return (new OfferFileRecordRelatedDto(file.Id, file.Version, OfferFileGrids.ToRecord(record)), fixable);
            case WorkItemFactory.CorrectionEntity:
                var correction = (await _query.ToListAsync(_corrections.GridRows().Where(c => c.Id == relatedId), cancellationToken)).FirstOrDefault();
                return correction is null ? (null, null) : (new CorrectionRelatedDto(CorrectionService.ToDto(correction, canResolve: true)), null);
            default:
                return (null, null);
        }
    }

    private IReadOnlyList<ActionStateDto> ActionsFor(WorkItemGridSource row, LinkStatus? studentStatus, bool? fixable, CorrectionDto? correction)
    {
        var open = row.Status != WorkItemStatus.Resolved;
        var mine = row.AssignedToId is not null && row.AssignedToId == _currentUser.UserId;
        var actions = new List<ActionStateDto>
        {
            new(ActionAssignToMe, open && !mine, !open ? ResolvedReason : mine ? "The item is already assigned to you." : null),
            new(ActionResolve, open, open ? null : ResolvedReason),
        };

        switch (row.Type)
        {
            case WorkItemType.LockedAccount:
                var locked = studentStatus == LinkStatus.Locked;
                var linkable = studentStatus is LinkStatus.NotLinked or LinkStatus.Locked;
                actions.Add(new(ActionUnlock, open && locked, !open ? ResolvedReason : locked ? null : "The record is not locked."));
                actions.Add(new(ActionLink, open && linkable, !open ? ResolvedReason : linkable ? null : "The record is already linked."));
                break;
            case WorkItemType.UnmatchedStudent:
                actions.Add(new(ActionSearchStudents, open, open ? null : ResolvedReason));
                actions.Add(new(ActionLink, open, open ? null : ResolvedReason));
                break;
            case WorkItemType.OfferFileError when fixable is not null:
                actions.Add(new(ActionFix, open && fixable.Value,
                    !open ? ResolvedReason : fixable.Value ? null : "The file is published. Fix the row in a new file version."));
                break;
            case WorkItemType.ProfileCorrection when correction is not null:
                // Approve and Reject resolve the item too; their state is the correction's.
                var approve = correction.Actions.First(a => a.Action == CorrectionService.ActionApprove);
                actions.Add(new(ActionApproveCorrection, approve.Allowed, approve.Reason));
                actions.Add(new(ActionRejectCorrection, approve.Allowed, approve.Reason));
                break;
        }

        return actions;
    }

    private IQueryable<WorkItemGridSource> Rows() => _items.GridRows(_clock.EasternToday);

    private bool Allowed() => ConsoleCaller.IsStaffOperator(_currentUser);

    private static string Last4(string sasid) => sasid.Length > SasidSuffixLength ? sasid[^SasidSuffixLength..] : sasid;

    private static WorkItemRowDto ToRow(WorkItemGridSource w) => new()
    {
        Id = w.Id,
        Number = w.Number,
        Type = w.Type,
        Priority = w.Priority,
        Status = w.Status,
        Student = w.StudentId is { } id
            ? new StudentRef(id, $"{w.StudentPreferredName ?? w.StudentFirstName} {w.StudentLastName}", w.StudentLastName ?? string.Empty,
                w.StudentFirstName ?? string.Empty, w.SasidLast4 ?? string.Empty)
            : null,
        Summary = w.Summary,
        AssignedTo = w.AssignedToId is { } userId ? new UserRef(userId, w.AssignedToName ?? string.Empty) : null,
        DueDate = w.DueDate,
        IsOverdue = w.IsOverdue,
        CreatedAt = w.CreatedAt,
    };
}
