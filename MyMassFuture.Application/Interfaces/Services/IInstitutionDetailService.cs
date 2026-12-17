using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Institutions;
using MyMassFuture.Shared.DTOs.OfferFiles;
using MyMassFuture.Shared.DTOs.Reference;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// The Institution detail page in the console (DHE_CONSOLE_PLAN.md section 8.3 "Institution detail"): one college's
/// record, delivery channel and figures, and its programs, offers, claims and history. DHE staff only: anyone else, and
/// an unknown college, gets 404. Changes go through the Reference Data sets and the claim forms, not here.
/// </summary>
public interface IInstitutionDetailService
{
    Task<ServiceResult<InstitutionDetailDto>> GetAsync(Guid institutionId, CancellationToken cancellationToken);

    /// <summary>The college's programs on the Programs reference grid (same fields, values and export).</summary>
    Task<ServiceResult<GridResult<ProgramRefDto>>> GetProgramsAsync(Guid institutionId, GridQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetProgramValuesAsync(Guid institutionId, GridValuesQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<GridFile>> ExportProgramsAsync(Guid institutionId, GridExportQuery query, CancellationToken cancellationToken);

    /// <summary>The college's offers on the console Offers grid (same fields, values and export).</summary>
    Task<ServiceResult<GridResult<ConsoleOfferRowDto>>> GetOffersAsync(Guid institutionId, GridQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetOfferValuesAsync(Guid institutionId, GridValuesQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<GridFile>> ExportOffersAsync(Guid institutionId, GridExportQuery query, CancellationToken cancellationToken);

    /// <summary>The college's submitted claims on the console Claims grid (same fields, values and export).</summary>
    Task<ServiceResult<GridResult<ClaimListRowDto>>> GetClaimsAsync(Guid institutionId, GridQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetClaimValuesAsync(Guid institutionId, GridValuesQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<GridFile>> ExportClaimsAsync(Guid institutionId, GridExportQuery query, CancellationToken cancellationToken);

    /// <summary>One page of the audit entries of the college, its programs and its delivery channels, newest first (pages start at 1).</summary>
    Task<ServiceResult<Paged<AuditEntryDto>>> GetHistoryAsync(Guid institutionId, int page, CancellationToken cancellationToken);
}
