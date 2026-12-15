namespace MyMassFuture.Core.Entities;

/// <summary>A report builder definition, owned by a user and optionally shared with roles.</summary>
public class SavedReport : BaseEntity
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Students, Offers, Claims, Deliveries, WorkItems.</summary>
    public string Dataset { get; set; } = string.Empty;

    /// <summary>JSON: rows, columns, values, filters and chart type.</summary>
    public string DefinitionJson { get; set; } = "{}";

    public Guid OwnerId { get; set; }
    public AppUser Owner { get; set; } = null!;

    /// <summary>Comma-separated role names.</summary>
    public string SharedWithRoles { get; set; } = string.Empty;
}
