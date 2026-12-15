using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.WorkItems;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>The console Work queue (DHE_CONSOLE_PLAN.md section 8.3 "Work queue"). DHE staff operators only.</summary>
public interface IWorkItemService
{
    Task<ServiceResult<GridResult<WorkItemRowDto>>> GetPageAsync(GridQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync(GridValuesQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<GridFile>> ExportAsync(GridExportQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<WorkItemCountsDto>> GetCountsAsync(CancellationToken cancellationToken);

    Task<ServiceResult<WorkItemDetailDto>> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Assigns open items to a staff operator (the caller when no user is given); New items become In progress.</summary>
    Task<ServiceResult<IReadOnlyList<WorkItemRowDto>>> AssignAsync(AssignWorkItemsRequest request, CancellationToken cancellationToken);

    /// <summary>Resolves an open item with a note of at least 10 characters.</summary>
    Task<ServiceResult<WorkItemDetailDto>> ResolveAsync(Guid id, ResolveWorkItemRequest request, CancellationToken cancellationToken);
}
