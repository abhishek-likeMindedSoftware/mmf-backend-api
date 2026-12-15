using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>A program of study at an institution.</summary>
public class Program : BaseEntity
{
    public Guid InstitutionId { get; set; }
    public Institution Institution { get; set; } = null!;

    /// <summary>Unique per institution.</summary>
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public Credential Credential { get; set; }

    public Guid InterestAreaId { get; set; }
    public InterestArea InterestArea { get; set; } = null!;

    /// <summary>Only these appear in the claim's program step.</summary>
    public bool DirectAdmissionEligible { get; set; }

    public bool IsActive { get; set; } = true;
}
