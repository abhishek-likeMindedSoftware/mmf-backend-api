using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Deliveries;
using MyMassFuture.Shared.DTOs.Grid;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// The console Deliveries pages (DHE_CONSOLE_PLAN.md section 11, C6): DHE staff see every delivery, a college user only its
/// own college's (another college's delivery is "not found"). Staff operators resend with a reason; the college acknowledges.
/// </summary>
public interface IDeliveryService
{
    Task<ServiceResult<GridResult<DeliveryRowDto>>> GetPageAsync(GridQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync(GridValuesQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<GridFile>> ExportAsync(GridExportQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<DeliveryDetailDto>> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Sends the same payload again as a new attempt. Staff operators only, with a reason of 10 to 500 characters.</summary>
    Task<ServiceResult<DeliveryDetailDto>> ResendAsync(Guid id, ReasonRequest request, CancellationToken cancellationToken);

    /// <summary>The college confirms it received these deliveries; rows that cannot be acknowledged come back in <c>skipped</c>.</summary>
    Task<ServiceResult<AcknowledgeResultDto>> AcknowledgeAsync(AcknowledgeDeliveriesRequest request, CancellationToken cancellationToken);
}
