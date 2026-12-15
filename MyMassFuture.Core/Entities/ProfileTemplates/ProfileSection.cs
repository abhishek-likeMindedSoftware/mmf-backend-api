namespace MyMassFuture.Core.Entities;

/// <summary>
/// A shared section, reusable across templates. Sections nest at most two levels. Adapted from axcces-manager
/// <c>ProfileSection</c>.
/// </summary>
public class ProfileSection : BaseEntity
{
    /// <summary>Lower snake case. Unique.</summary>
    public string SectionKey { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>Null means top level. A sub-section cannot have sub-sections.</summary>
    public Guid? ParentSectionId { get; set; }
    public ProfileSection? ParentSection { get; set; }

    /// <summary>The person adds entries. Holds no bound and no File questions.</summary>
    public bool IsRepeatable { get; set; }

    public int? MinEntries { get; set; }

    /// <summary>At most 20.</summary>
    public int? MaxEntries { get; set; }

    /// <summary>JSON <c>ProfileRuleSet</c>: when the whole section shows.</summary>
    public string? RulesJson { get; set; }

    /// <summary>JSON: title and description per language.</summary>
    public string? TranslationsJson { get; set; }

    public int SortOrder { get; set; }

    /// <summary>Null for a global section. Set to the college whose own form uses this copy.</summary>
    public Guid? OwnerInstitutionId { get; set; }

    public bool IsActive { get; set; } = true;

    public ICollection<ProfileSection> SubSections { get; set; } = [];
    public ICollection<ProfileSectionQuestion> Questions { get; set; } = [];
}
