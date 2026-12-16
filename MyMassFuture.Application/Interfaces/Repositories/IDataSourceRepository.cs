using MyMassFuture.Application.Models.DataSources;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.DTOs.DataSources;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>Data sources, their runs and their field mappings (DHE_CONSOLE_PLAN.md section 8.3, Data sources). Saving is the service's job.</summary>
public interface IDataSourceRepository
{
    /// <summary>Every data source, by name (no tracking).</summary>
    Task<IReadOnlyList<DataSourceView>> ListAsync(CancellationToken cancellationToken);

    /// <summary>The data source (no tracking), or null when unknown.</summary>
    Task<DataSourceView?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The latest <paramref name="max"/> runs of the source, newest first.</summary>
    Task<IReadOnlyList<DataSourceRunView>> GetRunsAsync(Guid id, int max, CancellationToken cancellationToken);

    /// <summary>The run, or null when unknown.</summary>
    Task<DataSourceRunView?> GetRunAsync(Guid runId, CancellationToken cancellationToken);

    /// <summary>The source's field mappings in their saved order.</summary>
    Task<IReadOnlyList<FieldMappingDto>> GetMappingsAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The data source, tracked (with its mappings when <paramref name="withMappings"/>), or null when unknown.</summary>
    Task<DataSource?> FindAsync(Guid id, bool withMappings, CancellationToken cancellationToken);

    /// <summary>The offer file source (inbound, file upload; the first made should there be two), tracked; null when there is none.</summary>
    Task<DataSource?> FindOfferFileSourceAsync(CancellationToken cancellationToken);

    /// <summary>True when a run of the source started after <paramref name="startedAfter"/> and has not ended.</summary>
    Task<bool> IsRunningAsync(Guid id, DateTime startedAfter, CancellationToken cancellationToken);

    void AddRun(DataSourceRun run);

    void AddMapping(FieldMapping mapping);

    /// <summary>Marks the mapping deleted (saved as a soft delete).</summary>
    void RemoveMapping(FieldMapping mapping);
}
