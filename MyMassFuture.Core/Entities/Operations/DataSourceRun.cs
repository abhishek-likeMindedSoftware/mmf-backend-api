using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>One run of a data source, with record counts.</summary>
public class DataSourceRun : BaseEntity
{
    public Guid DataSourceId { get; set; }
    public DataSource DataSource { get; set; } = null!;

    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public RunStatus Status { get; set; }
    public int RecordsRead { get; set; }
    public int RecordsLoaded { get; set; }
    public int RecordsFailed { get; set; }
    public string? Message { get; set; }
    public string? TriggeredByUserName { get; set; }
}
