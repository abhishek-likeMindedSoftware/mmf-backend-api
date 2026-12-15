namespace MyMassFuture.Core.Entities;

/// <summary>An acknowledgment the student accepted on a claim, with the template version.</summary>
public class ClaimAcknowledgment : BaseEntity
{
    public Guid ClaimId { get; set; }
    public Claim Claim { get; set; } = null!;

    public Guid AcknowledgmentTemplateId { get; set; }
    public AcknowledgmentTemplate AcknowledgmentTemplate { get; set; } = null!;

    public int TemplateVersion { get; set; }
    public DateTime AcceptedAt { get; set; }
}
