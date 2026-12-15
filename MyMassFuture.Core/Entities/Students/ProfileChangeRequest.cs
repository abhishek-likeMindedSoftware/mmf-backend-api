using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>A student's request to correct a read-only field, or an address change that needs DHE review.</summary>
public class ProfileChangeRequest : BaseEntity
{
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public string FieldName { get; set; } = string.Empty;

    /// <summary>Snapshot at request time.</summary>
    public string CurrentValue { get; set; } = string.Empty;

    public string RequestedValue { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;

    public Guid? SupportingDocumentId { get; set; }
    public StudentDocument? SupportingDocument { get; set; }

    public ChangeRequestStatus Status { get; set; } = ChangeRequestStatus.Submitted;
    public string? ReviewedByUserName { get; set; }
    public DateTime? ReviewedAt { get; set; }

    /// <summary>Required to approve or reject.</summary>
    public string? ResolutionNote { get; set; }

    public Guid? WorkQueueItemId { get; set; }
    public WorkQueueItem? WorkQueueItem { get; set; }
}
