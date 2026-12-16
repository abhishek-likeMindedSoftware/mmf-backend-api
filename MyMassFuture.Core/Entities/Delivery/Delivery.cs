using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>A claim (or withdrawal) sent to an institution as an enrollment intent record.</summary>
public class Delivery : BaseEntity
{
    public Guid ClaimId { get; set; }
    public Claim Claim { get; set; } = null!;

    public Guid InstitutionId { get; set; }
    public Institution Institution { get; set; } = null!;

    public Guid ChannelId { get; set; }
    public InstitutionChannel Channel { get; set; } = null!;

    /// <summary>A claim, or the withdrawal of one (payload <c>"action"</c>).</summary>
    public DeliveryAction Action { get; set; } = DeliveryAction.Claim;

    public DeliveryStatus Status { get; set; } = DeliveryStatus.Queued;
    public int AttemptCount { get; set; }
    public DateTime? LastAttemptAt { get; set; }
    public DateTime? NextAttemptAt { get; set; }
    public string? LastError { get; set; }
    public string PayloadVersion { get; set; } = "1.0";

    /// <summary>JSON: the exact record sent (03-business-rules.md section 6).</summary>
    public string PayloadJson { get; set; } = "{}";

    public DateTime? AcknowledgedAt { get; set; }
    public string? AcknowledgedByUserName { get; set; }

    public ICollection<DeliveryAttempt> Attempts { get; set; } = [];
}
