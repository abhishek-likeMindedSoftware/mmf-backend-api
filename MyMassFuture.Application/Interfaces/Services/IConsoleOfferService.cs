using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.OfferFiles;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// The console Offers pages (DHE_CONSOLE_PLAN.md section 8.3, Offers and claims): every offer for DHE staff, its detail, and
/// Withdraw for Program Administrators. Anyone else gets 404.
/// </summary>
public interface IConsoleOfferService
{
    Task<ServiceResult<GridResult<ConsoleOfferRowDto>>> GetPageAsync(GridQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync(GridValuesQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<GridFile>> ExportAsync(GridExportQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<ConsoleOfferDetailDto>> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Takes an Available offer back with a reason: the student no longer sees it and gets an in-app notice. A claimed offer is
    /// refused (withdraw the claim first); a withdrawn, expired or superseded offer cannot be withdrawn again.
    /// </summary>
    Task<ServiceResult<ConsoleOfferDetailDto>> WithdrawAsync(Guid id, ReasonRequest request, CancellationToken cancellationToken);
}
