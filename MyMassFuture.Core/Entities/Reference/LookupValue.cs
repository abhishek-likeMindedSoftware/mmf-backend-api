namespace MyMassFuture.Core.Entities;

/// <summary>
/// A coded value in a <see cref="Entities.LookupCategory"/>: Relationship, Language, Priority, WithdrawReason,
/// CorrectionReason, and the choice lists of profile questions. Unique on (LookupCategoryId, Code). The category is fixed
/// once the value is created.
/// </summary>
public class LookupValue : BaseEntity
{
    public Guid LookupCategoryId { get; set; }
    public LookupCategory LookupCategory { get; set; } = null!;

    public string Code { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;

    /// <summary>JSON: the label per language, for profile question choices.</summary>
    public string? TranslationsJson { get; set; }

    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}
