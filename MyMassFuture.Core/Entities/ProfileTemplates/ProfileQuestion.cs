using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>
/// A question in the shared question bank (02-data-model.md section 12). Answers point at the question, not a
/// template, so they carry across versions and terms. Never deleted; set <see cref="IsActive"/> false.
/// Adapted from axcces-manager <c>ProfileQuestion</c>.
/// </summary>
public class ProfileQuestion : BaseEntity
{
    /// <summary>Lower snake case, e.g. <c>first_generation</c>. Unique. Cannot change once answered.</summary>
    public string QuestionKey { get; set; } = string.Empty;

    public string Label { get; set; } = string.Empty;
    public string? HelpText { get; set; }
    public string? Placeholder { get; set; }

    /// <summary>Cannot change once answered.</summary>
    public ProfileFieldType FieldType { get; set; }

    /// <summary>The LookupValue category holding the choices (SingleChoice and MultiChoice). Cannot change once answered.</summary>
    public string? ChoiceCategory { get; set; }

    /// <summary>JSON: minLength, maxLength, min, max, pattern, acceptedFileTypes, markdown, statement.</summary>
    public string? ConfigJson { get; set; }

    /// <summary>
    /// Set for a bound question: the value is the record's column and the FieldPolicy decides edits. Never has
    /// <see cref="ProfileAnswer"/> rows. Unique when not null.
    /// </summary>
    public Guid? BoundFieldPolicyId { get; set; }
    public FieldPolicy? BoundFieldPolicy { get; set; }

    /// <summary>False keeps the answer for DHE only: not sent to colleges, not shown to institution users.</summary>
    public bool IncludeInDelivery { get; set; } = true;

    /// <summary>JSON: label, help text and placeholder per language (es, zh, ar, ru).</summary>
    public string? TranslationsJson { get; set; }

    /// <summary>Null for a global question (shared by every college, never edited by a college). Set to the college that copied it.</summary>
    public Guid? OwnerInstitutionId { get; set; }

    public bool IsActive { get; set; } = true;
}
