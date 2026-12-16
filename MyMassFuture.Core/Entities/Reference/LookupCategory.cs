namespace MyMassFuture.Core.Entities;

/// <summary>
/// A list of coded values (02-data-model.md section 1). Its <see cref="Values"/> point at it by id; profile choice
/// questions name it by <see cref="Code"/> (<c>ProfileQuestion.ChoiceCategory</c>), the stable key in question config,
/// the shared rule case files and the portal. Staff add new lists in Reference Data; a system list is one the code
/// depends on (Priority, Relationship, Language, WithdrawReason, CorrectionReason) and stays active. Unique on
/// <see cref="Code"/>.
/// </summary>
public class LookupCategory : BaseEntity
{
    /// <summary>PascalCase letters and digits, starting with a letter (<c>SupportNeeds</c>). Fixed once created.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>The list's name for people, plural and in sentence case ("Support needs").</summary>
    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>The code depends on this list, so it cannot be deactivated.</summary>
    public bool IsSystem { get; set; }

    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<LookupValue> Values { get; set; } = new List<LookupValue>();
}
