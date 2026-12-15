namespace MyMassFuture.Core.Entities;

/// <summary>A start term and its claim window. Only one term is current.</summary>
public class Term : BaseEntity
{
    /// <summary><c>FA2027</c>. Unique.</summary>
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public DateTime ClaimWindowOpensAt { get; set; }
    public DateTime ClaimDeadlineAt { get; set; }
    public DateTime? ChangeSelectionDeadlineAt { get; set; }
    public bool IsCurrent { get; set; }
}
