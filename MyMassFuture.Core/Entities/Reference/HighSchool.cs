namespace MyMassFuture.Core.Entities;

/// <summary>A Massachusetts high school (DESE organization).</summary>
public class HighSchool : BaseEntity
{
    public string DeseOrgCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string District { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}
