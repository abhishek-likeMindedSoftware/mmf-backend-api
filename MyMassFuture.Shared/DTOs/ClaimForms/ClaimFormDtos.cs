using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.ClaimForms;

/// <summary>One question as it appears in a college's claim form.</summary>
/// <param name="IsShared">True for a global question (every college uses it). Changing its wording makes the college its own copy.</param>
public sealed record ClaimFormQuestionDto(
    Guid QuestionId, string QuestionKey, string SectionTitle, string Label, string? HelpText, ProfileFieldType FieldType,
    string? ChoiceCategory, bool IsRequired, bool IsActive, bool IncludeInDelivery, bool IsShared, bool HasShowRule, int SortOrder);

/// <summary>One version of the form: the published one, or the draft being edited.</summary>
public sealed record ClaimFormVersionDto(
    Guid TemplateId, string Code, int Version, PublishStatus Status, DateTime? PublishedAt, string? PublishedBy,
    IReadOnlyList<ClaimFormQuestionDto> Questions);

/// <summary>
/// What a college (or DHE for a college) sees: which form applies, the draft if one is open, and what the caller may do.
/// <c>UsesStandardForm</c> is true until the college changes something.
/// </summary>
public sealed record ClaimFormDto(
    Guid InstitutionId, string InstitutionName, bool UsesStandardForm, ClaimFormVersionDto? Published, ClaimFormVersionDto? Draft, bool CanEdit);

/// <summary>Add a question to the draft, or change one. <c>BaseVersion</c> is the draft version the editor loaded; if the draft moved on, the save is refused.</summary>
public sealed class SaveClaimQuestionRequest
{
    public string Label { get; init; } = string.Empty;
    public string? HelpText { get; init; }
    public ProfileFieldType FieldType { get; init; } = ProfileFieldType.ShortText;
    public string? ChoiceCategory { get; init; }
    public bool IsRequired { get; init; }
    public bool IncludeInDelivery { get; init; } = true;
    public bool IsActive { get; init; } = true;
    public int? BaseVersion { get; init; }
    public string? Note { get; init; }
}

public sealed record ClaimFormNoteRequest(string? Note, int? BaseVersion);

/// <summary>One row of the college picker: which form a college uses and whether a draft is open.</summary>
public sealed record ClaimFormSummaryDto(Guid InstitutionId, string Name, string ShortName, bool UsesStandardForm, bool HasDraft, int Version);

/// <summary>
/// The id the claim form routes use for the DHE standard form itself (<c>/api/console/claim-forms/{id}</c>): the one every college without
/// its own form uses. DHE staff edit it like a college's form; a college user never reaches it.
/// </summary>
public static class ClaimFormIds
{
    public static readonly Guid Standard = Guid.Empty;
}
