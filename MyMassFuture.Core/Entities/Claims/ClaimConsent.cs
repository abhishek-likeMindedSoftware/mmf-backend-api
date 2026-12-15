using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>A consent given on a claim by the student or a guardian, with the template version.</summary>
public class ClaimConsent : BaseEntity
{
    public Guid ClaimId { get; set; }
    public Claim Claim { get; set; } = null!;

    public Guid ConsentTemplateId { get; set; }
    public ConsentTemplate ConsentTemplate { get; set; } = null!;

    public int TemplateVersion { get; set; }
    public ConsentParty GrantedBy { get; set; }

    public Guid? GuardianId { get; set; }
    public Guardian? Guardian { get; set; }

    public DateTime GrantedAt { get; set; }
}
