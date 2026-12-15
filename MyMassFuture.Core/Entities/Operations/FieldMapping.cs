using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>Maps one source column of a data source to an entity field, with a transform.</summary>
public class FieldMapping : BaseEntity
{
    public Guid DataSourceId { get; set; }
    public DataSource DataSource { get; set; } = null!;

    public string SourceField { get; set; } = string.Empty;
    public string TargetEntity { get; set; } = string.Empty;
    public string TargetField { get; set; } = string.Empty;
    public FieldTransform Transform { get; set; }
    public bool IsRequired { get; set; }
    public int SortOrder { get; set; }
}
