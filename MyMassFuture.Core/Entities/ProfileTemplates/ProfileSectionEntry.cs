namespace MyMassFuture.Core.Entities;

/// <summary>One entry of a repeatable section. Removing it removes its answers. Exactly one of Student or Guardian is set.</summary>
public class ProfileSectionEntry : BaseEntity
{
    public Guid SectionId { get; set; }
    public ProfileSection Section { get; set; } = null!;

    public Guid? StudentId { get; set; }
    public Student? Student { get; set; }

    public Guid? GuardianId { get; set; }
    public Guardian? Guardian { get; set; }

    public Guid? ClaimId { get; set; }
    public Claim? Claim { get; set; }

    public int SortOrder { get; set; }

    public ICollection<ProfileAnswer> Answers { get; set; } = [];
}
