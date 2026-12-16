using System.Text.Json.Serialization;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.OfferFiles;
using MyMassFuture.Shared.DTOs.Students;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.WorkItems;

/// <summary>A row of the Work queue grid (DHE_CONSOLE_PLAN.md section 8.2, <c>WorkItemRowDto</c>).</summary>
public class WorkItemRowDto
{
    public Guid Id { get; init; }

    /// <summary><c>WQ-1042</c>.</summary>
    public string Number { get; init; } = string.Empty;
    public WorkItemType Type { get; init; }
    public Priority Priority { get; init; }
    public WorkItemStatus Status { get; init; }
    public StudentRef? Student { get; init; }
    public string Summary { get; init; } = string.Empty;
    public UserRef? AssignedTo { get; init; }
    public DateOnly DueDate { get; init; }

    /// <summary>Open and due before today (Eastern Time).</summary>
    public bool IsOverdue { get; init; }
    public DateTime CreatedAt { get; init; }
}

/// <summary><c>GET /api/console/work-items/counts</c>: the numbers on the filter chips, open items only.</summary>
public sealed record WorkItemCountsDto(int AllOpen, IReadOnlyDictionary<WorkItemType, int> ByType, int AssignedToMe, int Overdue);

/// <summary><c>GET /api/console/work-items/{id}</c>: the item, its related record inline, the student card and the history.</summary>
public sealed class WorkItemDetailDto : WorkItemRowDto
{
    public WorkItemRelatedDto? Related { get; init; }
    public StudentSummaryDto? StudentSummary { get; init; }
    public IReadOnlyList<AuditEntryDto> History { get; init; } = [];
    public string? ResolutionNote { get; init; }
    public DateTime? ResolvedAt { get; init; }

    /// <summary>The display name of the person who resolved it.</summary>
    public string? ResolvedBy { get; init; }

    /// <summary>Unlock, LinkToStudent, SearchStudents, Fix, ApproveCorrection, RejectCorrection and Resolve, as they apply to this item.</summary>
    public IReadOnlyList<ActionStateDto> Actions { get; init; } = [];
}

/// <summary>The record a work item is about, by <c>kind</c> (DHE_CONSOLE_PLAN.md section 8.2, <c>WorkItemRelated</c>).</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(LinkAttemptsRelatedDto), LinkAttemptsRelatedDto.KindName)]
[JsonDerivedType(typeof(OfferFileRecordRelatedDto), OfferFileRecordRelatedDto.KindName)]
[JsonDerivedType(typeof(CorrectionRelatedDto), CorrectionRelatedDto.KindName)]
public abstract record WorkItemRelatedDto;

/// <summary>Locked accounts and unmatched students: every linking attempt of the account, newest first.</summary>
public sealed record LinkAttemptsRelatedDto(IReadOnlyList<LinkAttemptDto> Attempts) : WorkItemRelatedDto
{
    public const string KindName = "LinkAttempts";
}

/// <summary>Offer file errors: the first row still in error, with its file.</summary>
public sealed record OfferFileRecordRelatedDto(Guid OfferFileId, int FileVersion, OfferFileRecordDto Record) : WorkItemRelatedDto
{
    public const string KindName = "OfferFileRecord";
}

/// <summary>Profile corrections: the request, with Approve and Reject.</summary>
public sealed record CorrectionRelatedDto(CorrectionDto Correction) : WorkItemRelatedDto
{
    public const string KindName = "ProfileChangeRequest";
}

/// <summary>Assigns open items to a staff user; a null user means the caller.</summary>
public sealed record AssignWorkItemsRequest(IReadOnlyList<Guid> Ids, Guid? AssignToUserId);

/// <summary>Resolves an item with a note of 10 to 1000 characters.</summary>
public sealed record ResolveWorkItemRequest(string Note);
