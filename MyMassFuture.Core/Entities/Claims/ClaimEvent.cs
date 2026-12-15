using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>The student-facing timeline (Activity). AuditLog is the full technical record.</summary>
public class ClaimEvent : BaseEntity
{
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public Guid? ClaimId { get; set; }
    public Claim? Claim { get; set; }

    public Guid? OfferId { get; set; }
    public Offer? Offer { get; set; }

    public ClaimEventType EventType { get; set; }

    /// <summary>Plain language, rendered in Activity.</summary>
    public string Summary { get; set; } = string.Empty;

    public ActorType ActorType { get; set; }
    public DateTime OccurredAt { get; set; }
}
