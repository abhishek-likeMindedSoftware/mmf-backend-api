using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>A checklist task definition that the task engine turns into <see cref="StudentTask"/>s.</summary>
public class TaskTemplate : BaseEntity
{
    public string Code { get; set; } = string.Empty;

    /// <summary>Merge fields allowed: <c>{{institution}}</c>.</summary>
    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }
    public TaskStage Stage { get; set; }
    public TaskCondition AppliesWhen { get; set; }
    public DueRule DueRule { get; set; }
    public int? DueDays { get; set; }
    public CompletionMode CompletionMode { get; set; }

    /// <summary>The ClaimEventType that completes it (System mode).</summary>
    public string? SystemEventCode { get; set; }

    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}
