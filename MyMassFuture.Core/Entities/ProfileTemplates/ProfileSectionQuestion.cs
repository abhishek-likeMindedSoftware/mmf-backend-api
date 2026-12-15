namespace MyMassFuture.Core.Entities;

/// <summary>Places a question in a section, with per-placement Required and rules. Unique on (Section, Question).</summary>
public class ProfileSectionQuestion : BaseEntity
{
    public Guid SectionId { get; set; }
    public ProfileSection Section { get; set; } = null!;

    public Guid QuestionId { get; set; }
    public ProfileQuestion Question { get; set; } = null!;

    public int SortOrder { get; set; }
    public bool IsRequired { get; set; }

    /// <summary>JSON <c>ProfileRuleSet</c>: show and require rules.</summary>
    public string? RulesJson { get; set; }

    public bool IsActive { get; set; } = true;
}
