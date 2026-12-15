namespace MyMassFuture.Core.Entities;

/// <summary>
/// A coded value in a category: Relationship, Language, Priority, WithdrawReason, CorrectionReason, and the choice
/// lists of profile questions. Unique on (Category, Code).
/// </summary>
public class LookupValue : BaseEntity
{
    public string Category { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;

    /// <summary>JSON: the label per language, for profile question choices.</summary>
    public string? TranslationsJson { get; set; }

    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}
