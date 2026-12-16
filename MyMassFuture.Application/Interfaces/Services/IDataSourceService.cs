using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.DataSources;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// The console Data Sources and Field Mappings pages (DHE_CONSOLE_PLAN.md sections 8.3 and 11, "Data"): staff operators read
/// and run sources, Program Administrators change the field mappings with a reason.
/// </summary>
public interface IDataSourceService
{
    Task<ServiceResult<IReadOnlyList<DataSourceRowDto>>> ListAsync(CancellationToken cancellationToken);

    Task<ServiceResult<DataSourceDetailDto>> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Runs the source now and returns the finished run (it runs inside the request until the background worker exists).</summary>
    Task<ServiceResult<DataSourceRunDto>> RunAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Replaces the source's mappings with the list in the request, in its order, with the reason on every audit row.</summary>
    Task<ServiceResult<DataSourceDetailDto>> UpdateMappingsAsync(Guid id, UpdateMappingsRequest request, CancellationToken cancellationToken);
}
