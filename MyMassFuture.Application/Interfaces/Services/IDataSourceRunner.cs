using MyMassFuture.Application.Models.DataSources;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Does the work of one kind of data source when staff press Run now (no background worker yet, MASTER_PLAN.md D8). A source
/// with no runner for its direction and type cannot be run (DATA_SOURCE_NOT_CONFIGURED); FileUpload sources never run.
/// </summary>
public interface IDataSourceRunner
{
    /// <summary>True when this runner does the work of sources with this direction and type.</summary>
    bool Handles(DataDirection direction, SourceType sourceType);

    /// <summary>Runs once now and saves its own changes; the caller records the run.</summary>
    Task<DataSourceRunOutcome> RunAsync(Guid dataSourceId, CancellationToken cancellationToken);
}
