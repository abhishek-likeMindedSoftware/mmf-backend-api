using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.DataSources;

/// <summary>A row of the console Data Sources list (<c>GET /api/console/data-sources</c>, DHE_CONSOLE_PLAN.md section 8.2).</summary>
public class DataSourceRowDto
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public DataDirection Direction { get; init; }
    public SourceType SourceType { get; init; }

    /// <summary>When the source runs, in words ("Nightly 02:00 ET", "Manual").</summary>
    public string? Schedule { get; init; }

    public bool IsActive { get; init; }
    public DateTime? LastRunAt { get; init; }
    public RunStatus? LastRunStatus { get; init; }
}

/// <summary>One run of a data source. <c>Status</c> is a <see cref="RunStatus"/> name, or <c>Running</c> while it has not ended.</summary>
public sealed record DataSourceRunDto(
    Guid Id,
    DateTime StartedAt,
    DateTime? EndedAt,
    string Status,
    int RecordsRead,
    int RecordsLoaded,
    int RecordsFailed,
    string? Message,
    string? TriggeredBy);

/// <summary>One field mapping. <c>Id</c> is null for a mapping added in the editor and not saved yet.</summary>
public sealed record FieldMappingDto(
    Guid? Id,
    string SourceField,
    string TargetEntity,
    string TargetField,
    FieldTransform Transform,
    bool IsRequired,
    int SortOrder);

/// <summary>A data source with its latest runs (newest first), its mappings in order and its actions (RunNow, EditMappings).</summary>
public sealed class DataSourceDetailDto : DataSourceRowDto
{
    public IReadOnlyList<DataSourceRunDto> Runs { get; init; } = [];
    public IReadOnlyList<FieldMappingDto> Mappings { get; init; } = [];
    public IReadOnlyList<ActionStateDto> Actions { get; init; } = [];
}

/// <summary>The whole mapping list of a source, as it should be saved, with the staff reason.</summary>
public sealed record UpdateMappingsRequest(IReadOnlyList<FieldMappingDto>? Mappings, string Reason);
