using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>
/// A versioned profile form for one scope: purpose, audience, term (null = every term) and, for claim questions,
/// institution (null = every college). One Published template per scope. Adapted from axcces-manager <c>ProfileTemplate</c>.
/// </summary>
public class ProfileTemplate : VersionedContent
{
    /// <summary>Same across versions. Unique with <see cref="VersionedContent.Version"/>.</summary>
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>Staff only.</summary>
    public string? Description { get; set; }

    public ProfileTemplatePurpose Purpose { get; set; }

    /// <summary>ClaimQuestions is always Student.</summary>
    public ProfileAudience Audience { get; set; }

    public Guid? TermId { get; set; }
    public Term? Term { get; set; }

    /// <summary>ClaimQuestions only.</summary>
    public Guid? InstitutionId { get; set; }
    public Institution? Institution { get; set; }

    public ICollection<ProfileTemplateSection> Sections { get; set; } = [];
}
