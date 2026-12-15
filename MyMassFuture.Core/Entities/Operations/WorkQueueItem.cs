using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>An exception for DHE staff to resolve. Overdue is computed from the due date.</summary>
public class WorkQueueItem : BaseEntity
{
    /// <summary><c>WQ-{sequence}</c>, e.g. WQ-1042. Unique.</summary>
    public string Number { get; set; } = string.Empty;

    public WorkItemType Type { get; set; }
    public Priority Priority { get; set; } = Priority.Normal;
    public WorkItemStatus Status { get; set; } = WorkItemStatus.New;

    public Guid? StudentId { get; set; }
    public Student? Student { get; set; }

    /// <summary><c>LinkAttempt</c>, <c>OfferFileRecord</c>, <c>Delivery</c>, <c>ProfileChangeRequest</c>, <c>MessageThread</c>.</summary>
    public string? RelatedEntityName { get; set; }

    public Guid? RelatedEntityId { get; set; }
    public string Summary { get; set; } = string.Empty;

    public Guid? AssignedToId { get; set; }
    public AppUser? AssignedTo { get; set; }

    /// <summary>Created plus 2 business days (High: 1).</summary>
    public DateOnly DueDate { get; set; }

    /// <summary>Required to resolve.</summary>
    public string? ResolutionNote { get; set; }

    public DateTime? ResolvedAt { get; set; }
    public string? ResolvedByUserName { get; set; }
}
