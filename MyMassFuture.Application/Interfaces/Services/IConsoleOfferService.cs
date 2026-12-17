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

    /// <summary>
    /// Program Administrator only: adds one offer by hand, checked like an offer file row. It joins the term's published offer file;
    /// the student gets an in-app notice. A second live offer for the same student, college and term is refused.
    /// </summary>
    Task<ServiceResult<ConsoleOfferDetailDto>> CreateAsync(CreateOfferRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Program Administrator only: deletes an offer, with its cost and aid, and keeps it in the audit log (a soft delete). An offer
    /// with a claim that is not withdrawn is refused.
    /// </summary>
    Task<ServiceResult> DeleteAsync(Guid id, ReasonRequest request, CancellationToken cancellationToken);
}
