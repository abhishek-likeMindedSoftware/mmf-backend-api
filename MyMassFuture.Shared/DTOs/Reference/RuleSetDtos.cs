using System.ComponentModel.DataAnnotations;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Reference;

// The three Rules sets on the reference data engine (DHE_CONSOLE_PLAN.md section 8.3, /console/reference/field-policies,
// identity-questions and task-templates; Program Administrators only). As for the other sets, each DTO is the grid row and
// the item of SaveReferenceRequest<T>; shape checks are here and the rules are in ReferenceDataService.

/// <summary>A row of <c>field-policies</c>: how one typed field shows in the profile (02-data-model.md section 2).</summary>
public sealed class FieldPolicyDto
{
    public const string FieldNamePattern = "^[A-Z][A-Za-z0-9]*$";
    public const string FieldNameMessage = "Enter the field's name as it is in the data model, such as PreferredName.";

    public Guid Id { get; set; }

    /// <summary>Student, StudentPreference or Guardian (<see cref="FieldPolicyValues.Entities"/>). Fixed once created.</summary>
    [Required, MaxLength(60)]
    public string EntityName { get; set; } = string.Empty;

    /// <summary>A field of that record. Unique with <see cref="EntityName"/> and fixed once created.</summary>
    [Required, MaxLength(60), RegularExpression(FieldNamePattern, ErrorMessage = FieldNameMessage)]
    public string FieldName { get; set; } = string.Empty;

    /// <summary>Identity, School, Contact or Preferences (<see cref="FieldPolicyValues.Sections"/>).</summary>
    [Required, MaxLength(40)]
    public string Section { get; set; } = string.Empty;

    [Required, MaxLength(80)]
    public string DisplayLabel { get; set; } = string.Empty;

    [Required, MaxLength(60)]
    public string SourceLabel { get; set; } = string.Empty;

    public bool StudentEditable { get; set; }

    /// <summary>An edit creates a profile change request; only for a field the student can edit.</summary>
    public bool RequiresDheReview { get; set; }

    [MaxLength(300)]
    public string? HelpText { get; set; }

    [Range(0, 10_000)]
    public int SortOrder { get; set; }
}

/// <summary>
/// A row of <c>identity-questions</c> (02-data-model.md section 3). Named apart from the portal's
/// <c>Linking.IdentityQuestionDto</c> (a question with its choices) so the API schema names stay unique.
/// </summary>
public sealed class IdentityQuestionRuleDto
{
    public Guid Id { get; set; }

    [Required, MaxLength(40), RegularExpression(ReferenceFieldRules.CodePattern, ErrorMessage = ReferenceFieldRules.CodeMessage)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(200)]
    public string Prompt { get; set; } = string.Empty;

    /// <summary>The student field with the right answer (<see cref="IdentityQuestionSources"/>).</summary>
    [Required, MaxLength(60)]
    public string SourceField { get; set; } = string.Empty;

    /// <summary>Every set has at least one school history question.</summary>
    public bool IsSchoolHistory { get; set; }

    /// <summary>The distractor rule that goes with the source field.</summary>
    [Required, MaxLength(60)]
    public string DistractorRule { get; set; } = string.Empty;

    /// <summary>The choices shown, before "None of these".</summary>
    [Range(IdentityQuestionSources.MinChoiceCount, IdentityQuestionSources.MaxChoiceCount)]
    public int ChoiceCount { get; set; } = 4;

    public bool IsActive { get; set; } = true;
}

/// <summary>A row of <c>task-templates</c>: a checklist task definition (02-data-model.md section 7).</summary>
public sealed class TaskTemplateDto
{
    /// <summary>The most days a due rule counts.</summary>
    public const int MaxDueDays = 365;

    public Guid Id { get; set; }

    [Required, MaxLength(40), RegularExpression(ReferenceFieldRules.CodePattern, ErrorMessage = ReferenceFieldRules.CodeMessage)]
    public string Code { get; set; } = string.Empty;

    /// <summary>May use the merge fields in <see cref="TaskTemplateMergeFields"/>.</summary>
    [Required, MaxLength(150)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; set; }

    public TaskStage Stage { get; set; }
    public TaskCondition AppliesWhen { get; set; }
    public DueRule DueRule { get; set; }

    /// <summary>Required for a due rule other than None, and empty for None.</summary>
    [Range(0, MaxDueDays)]
    public int? DueDays { get; set; }

    public CompletionMode CompletionMode { get; set; }

    /// <summary>The <see cref="ClaimEventType"/> that completes a System task; empty for a Student task.</summary>
    [MaxLength(40)]
    public string? SystemEventCode { get; set; }

    [Range(0, 10_000)]
    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;
}
