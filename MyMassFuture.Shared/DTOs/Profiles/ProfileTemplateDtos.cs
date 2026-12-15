using System.Text.Json;
using System.Text.Json.Serialization;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Profiles;

// The console contract for profile templates (DHE_CONSOLE_PLAN.md section 8.2) and the rendered form (portal plan 8.2).

/// <summary>One condition of a rule: <c>{ fact, op, value }</c>. Operators are listed in <see cref="ProfileRuleOps"/>.</summary>
public sealed record ProfileCondition(
    string Fact,
    string Op,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? Value = null);

/// <summary>Conditions joined by <c>all</c> (the default) or <c>any</c>.</summary>
public sealed record ProfileConditionGroup(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Match,
    IReadOnlyList<ProfileCondition> Conditions);

/// <summary>The show and require rules of a section or a placed question (03-business-rules.md section 2.1).</summary>
public sealed record ProfileRuleSet(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ProfileConditionGroup? ShowWhen,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ProfileConditionGroup? RequireWhen);

public static class ProfileRuleOps
{
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        "isTrue", "isFalse", "isFilled", "isBlank", "eq", "neq", "gt", "gte", "lt", "lte", "in", "contains",
    };
}

/// <summary>A Matrix row or column.</summary>
public sealed record ProfileMatrixOption(string Code, string Label);

/// <summary>
/// Per field type settings (docs/mymassfuture/profile-question-types.md section 2, which lists the types, limits and
/// defaults of every key); unset settings are left out of the JSON. The API keeps only the keys that apply to the type.
/// </summary>
public sealed record ProfileQuestionConfig
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? MinLength { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? MaxLength { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Pattern { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? PatternMessage { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? Min { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? Max { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Step { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Decimals { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? AllowCents { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? MinDate { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? MaxDate { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? DateRule { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Unique { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? PhoneCountry { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Display { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<string>? AllowedChoices { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? MinSelections { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? MaxSelections { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? MaxItems { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<string>? AcceptedFileTypes { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? MaxSizeMb { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<string>? AllowedStates { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ZipFormat { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<ProfileMatrixOption>? Rows { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<ProfileMatrixOption>? Columns { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? MultiplePerRow { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? RequireEveryRow { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<string>? LockedCells { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Statement { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? MatchFact { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Source { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ReferenceKey { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Expression { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ResultType { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? StoreResult { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? DefaultValue { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Markdown { get; init; }
}

public sealed record SectionTranslationDto(string Title, string? Description);

public sealed record QuestionTranslationDto(string Label, string? HelpText, string? Placeholder);

public class ProfileTemplateRowDto
{
    public Guid Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public ProfileTemplatePurpose Purpose { get; init; }
    public ProfileAudience Audience { get; init; }
    public string? TermCode { get; init; }
    public string? InstitutionCode { get; init; }
    public int Version { get; init; }
    public PublishStatus Status { get; init; }
    public int SectionCount { get; init; }
    public int QuestionCount { get; init; }
    public int SubmissionCount { get; init; }
    public DateTime? PublishedAt { get; init; }
    public string? PublishedBy { get; init; }
}

public sealed class ProfileTemplateDetailDto : ProfileTemplateRowDto
{
    public string? Description { get; init; }

    /// <summary>Top-level placements, in order.</summary>
    public IReadOnlyList<ProfileTemplatePlacementDto> Sections { get; init; } = [];

    /// <summary>The placed sections (with their sub-sections) and their questions.</summary>
    public ProfileLibraryDto Library { get; init; } = new([], []);

    public IReadOnlyList<ProfileTemplateVersionDto> OtherVersions { get; init; } = [];

    /// <summary>Edit, NewVersion, Publish, Retire.</summary>
    public IReadOnlyList<ActionStateDto> Actions { get; init; } = [];
}

public sealed record ProfileTemplatePlacementDto(Guid SectionId, int SortOrder);

public sealed record ProfileLibraryDto(IReadOnlyList<ProfileSectionAdminDto> Sections, IReadOnlyList<ProfileQuestionAdminDto> Questions);

public sealed record ProfileTemplateVersionDto(Guid Id, int Version, PublishStatus Status);

public sealed record ProfileTemplateUseDto(Guid Id, string Code, int Version, PublishStatus Status);

public sealed record ProfileSectionUseDto(Guid Id, string SectionKey);

public sealed class SaveProfileTemplateRequest
{
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public ProfileTemplatePurpose Purpose { get; init; }
    public ProfileAudience Audience { get; init; }
    public string? TermCode { get; init; }
    public string? InstitutionCode { get; init; }
    public IReadOnlyList<Guid> SectionIds { get; init; } = [];
    public Guid? CopyFromId { get; init; }
}

public sealed record ProfileSectionQuestionDto(Guid QuestionId, int SortOrder, bool IsRequired, ProfileRuleSet? Rules, bool IsActive);

/// <summary>The editable part of a section (<c>SaveProfileSectionRequest.item</c>).</summary>
public class ProfileSectionItem
{
    public string SectionKey { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string? Description { get; init; }
    public Guid? ParentSectionId { get; init; }
    public bool IsRepeatable { get; init; }
    public int? MinEntries { get; init; }
    public int? MaxEntries { get; init; }
    public ProfileRuleSet? Rules { get; init; }
    public int SortOrder { get; init; }
    public bool IsActive { get; init; } = true;
    public IReadOnlyDictionary<string, SectionTranslationDto> Translations { get; init; } = new Dictionary<string, SectionTranslationDto>();
    public IReadOnlyList<ProfileSectionQuestionDto> Questions { get; init; } = [];
}

public sealed class ProfileSectionAdminDto : ProfileSectionItem
{
    public Guid Id { get; init; }
    public IReadOnlyList<Guid> SubSectionIds { get; init; } = [];
    public IReadOnlyList<ProfileTemplateUseDto> UsedInTemplates { get; init; } = [];
}

/// <summary>The editable part of a question (<c>SaveProfileQuestionRequest.item</c>).</summary>
public class ProfileQuestionItem
{
    public string QuestionKey { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public string? HelpText { get; init; }
    public string? Placeholder { get; init; }
    public ProfileFieldType FieldType { get; init; }
    public string? ChoiceCategory { get; init; }
    public ProfileQuestionConfig Config { get; init; } = new();
    public bool IncludeInDelivery { get; init; } = true;
    public bool IsActive { get; init; } = true;
    public IReadOnlyDictionary<string, QuestionTranslationDto> Translations { get; init; } = new Dictionary<string, QuestionTranslationDto>();
}

public sealed class ProfileQuestionAdminDto : ProfileQuestionItem
{
    public Guid Id { get; init; }

    /// <summary><c>Student.FirstName</c> when bound to a FieldPolicy.</summary>
    public string? BoundField { get; init; }

    /// <summary>Above 0 locks the key, type and choice category.</summary>
    public int AnswerCount { get; init; }

    public IReadOnlyList<ProfileSectionUseDto> UsedInSections { get; init; } = [];
}

public sealed class SaveProfileSectionRequest
{
    public ProfileSectionItem Item { get; init; } = new();
    public string Reason { get; init; } = string.Empty;
}

public sealed class SaveProfileQuestionRequest
{
    public ProfileQuestionItem Item { get; init; } = new();
    public string Reason { get; init; } = string.Empty;
}

public sealed record ProfileTemplateProblemDto(string? SectionKey, string? QuestionKey, string Message);

/// <summary>The <c>data</c> of PROFILE_TEMPLATE_INVALID.</summary>
public sealed record ProfileTemplateProblemsDto(IReadOnlyList<ProfileTemplateProblemDto> Errors);

// ---------- the rendered form (portal plan 8.2) ----------

public sealed record ProfileChoiceDto(string Code, string Label);

public sealed record PendingCorrectionDto(string RequestedValue, DateTime SubmittedAt, string Status);

public sealed record ProfileQuestionDto
{
    public string Key { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public string? HelpText { get; init; }
    public string? Placeholder { get; init; }
    public ProfileFieldType FieldType { get; init; }
    public IReadOnlyList<ProfileChoiceDto>? Choices { get; init; }
    public ProfileQuestionConfig Config { get; init; } = new();

    /// <summary>Whose answer the question shows and edits: its own key, or a Reference's target. Values and facts use it.</summary>
    public string ValueKey { get; init; } = string.Empty;

    /// <summary>A Reference's target key (sent with the target's field type, choices and config), otherwise null.</summary>
    public string? ReferenceKey { get; init; }

    /// <summary>When the stored answer was saved (Acknowledgement and Signature show "Signed on").</summary>
    public DateTime? AnsweredAt { get; init; }

    public bool IsRequired { get; init; }
    public ProfileRuleSet? Rules { get; init; }
    public string? BoundField { get; init; }
    public string? SourceLabel { get; init; }
    public bool Editable { get; init; }
    public bool RequiresReview { get; init; }

    /// <summary>Text, number, bool, a list of choice codes, an address object, a matrix map, or null.</summary>
    public object? Value { get; init; }

    public string? DisplayValue { get; init; }
    public PendingCorrectionDto? PendingCorrection { get; init; }
}

public sealed record ProfileEntryDto(Guid Id, IReadOnlyDictionary<string, object?> Values);

public sealed record ProfileSectionDto
{
    public string Key { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string? Description { get; init; }
    public ProfileRuleSet? Rules { get; init; }
    public bool IsRepeatable { get; init; }
    public int? MinEntries { get; init; }
    public int? MaxEntries { get; init; }
    public IReadOnlyList<ProfileQuestionDto> Questions { get; init; } = [];
    public IReadOnlyList<ProfileEntryDto>? Entries { get; init; }
    public IReadOnlyList<ProfileSectionDto> SubSections { get; init; } = [];
}

public sealed record MissingRequiredDto(string SectionKey, string QuestionKey, string Label);

public sealed record ProfileFormDto
{
    public string TemplateCode { get; init; } = string.Empty;
    public int TemplateVersion { get; init; }
    public string Title { get; init; } = string.Empty;
    public bool ReadOnly { get; init; }
    public IReadOnlyDictionary<string, object?> Facts { get; init; } = new Dictionary<string, object?>();
    public int CompletenessPercent { get; init; }
    public IReadOnlyList<MissingRequiredDto> MissingRequired { get; init; } = [];
    public IReadOnlyList<ProfileSectionDto> Sections { get; init; } = [];
}

// ---------- checking preview answers on the server (profile-question-types.md section 7) ----------

/// <summary>One repeatable entry as the form edits it. The id is the client's (new entries are not Guids).</summary>
public sealed record PreviewCheckEntry(string Id, IReadOnlyDictionary<string, JsonElement>? Values);

/// <summary>The preview's values: <c>values</c> keyed by valueKey, <c>entries</c> by section key.</summary>
public sealed class PreviewCheckRequest
{
    public string? Lang { get; init; }
    public Guid? StudentId { get; init; }
    public IReadOnlyDictionary<string, JsonElement> Values { get; init; } = new Dictionary<string, JsonElement>();
    public IReadOnlyDictionary<string, IReadOnlyList<PreviewCheckEntry>> Entries { get; init; } = new Dictionary<string, IReadOnlyList<PreviewCheckEntry>>();
}

/// <summary>The error codes of one shown question (keyed by its valueKey); EntryId is set inside a repeatable entry.</summary>
public sealed record PreviewCheckErrorDto(string SectionKey, string? EntryId, string QuestionKey, IReadOnlyList<string> Codes);

/// <summary>Every failing question, and the top-level Calculation results by question key.</summary>
public sealed record PreviewCheckDto(IReadOnlyList<PreviewCheckErrorDto> Errors, IReadOnlyDictionary<string, object?> Calculated);
