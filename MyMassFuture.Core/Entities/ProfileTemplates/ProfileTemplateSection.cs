namespace MyMassFuture.Core.Entities;

/// <summary>Places a top-level section in one template version. Unique on (Template, Section).</summary>
public class ProfileTemplateSection : BaseEntity
{
    public Guid TemplateId { get; set; }
    public ProfileTemplate Template { get; set; } = null!;

    public Guid SectionId { get; set; }
    public ProfileSection Section { get; set; } = null!;

    public int SortOrder { get; set; }
}
