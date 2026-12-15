using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>An inbound or outbound data feed: the DESE student file, the offer file, institution delivery.</summary>
public class DataSource : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public DataDirection Direction { get; set; }
    public SourceType SourceType { get; set; }

    /// <summary>A cron expression or "Manual".</summary>
    public string? Schedule { get; set; }

    public bool IsActive { get; set; } = true;
    public DateTime? LastRunAt { get; set; }
    public RunStatus? LastRunStatus { get; set; }

    public ICollection<DataSourceRun> Runs { get; set; } = [];
    public ICollection<FieldMapping> FieldMappings { get; set; } = [];
}
