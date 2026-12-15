namespace MyMassFuture.Core.Entities;

/// <summary>Business, Health, STEM, Education, Arts, Social sciences, Trades and technology, Undecided.</summary>
public class InterestArea : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int SortOrder { get; set; }
}
