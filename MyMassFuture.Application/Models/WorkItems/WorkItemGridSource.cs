using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Models.WorkItems;

/// <summary>The flat query row of the Work queue grid; every column is one SQL expression.</summary>
public sealed class WorkItemGridSource
{
    public Guid Id { get; init; }
    public string Number { get; init; } = string.Empty;
    public WorkItemType Type { get; init; }
    public Priority Priority { get; init; }
    public WorkItemStatus Status { get; init; }
    public Guid? StudentId { get; init; }
    public string? StudentFirstName { get; init; }
    public string? StudentLastName { get; init; }
    public string? StudentPreferredName { get; init; }

    /// <summary>"Last, First" for sorting, filtering and search; null when the item has no student.</summary>
    public string? StudentName { get; init; }
    public string? SasidLast4 { get; init; }
    public string Summary { get; init; } = string.Empty;
    public Guid? AssignedToId { get; init; }
    public string? AssignedToName { get; init; }
    public DateOnly DueDate { get; init; }

    /// <summary>Not resolved and due before the Eastern date the query was built for.</summary>
    public bool IsOverdue { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? ResolvedAt { get; init; }
    public string? RelatedEntityName { get; init; }
    public Guid? RelatedEntityId { get; init; }
    public string? ResolutionNote { get; init; }

    /// <summary>The resolver's display name, or the stored username when the account is gone.</summary>
    public string? ResolvedBy { get; init; }
}

/// <summary>The open-item counts behind the Work queue chips and the Overview's "Actions waiting on you" (overdue by type).</summary>
public sealed record WorkItemCountsView(
    int AllOpen,
    IReadOnlyDictionary<WorkItemType, int> ByType,
    int AssignedToMe,
    int Overdue,
    IReadOnlyDictionary<WorkItemType, int> OverdueByType);
