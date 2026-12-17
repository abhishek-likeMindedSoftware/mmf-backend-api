using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Claims;
using MyMassFuture.Application.Models.OfferFiles;
using MyMassFuture.Application.Services.Claims;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Application.Services.OfferFiles;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Institutions;
using MyMassFuture.Shared.DTOs.OfferFiles;
using MyMassFuture.Shared.DTOs.Reference;

namespace MyMassFuture.Application.Services.Reference;

/// <inheritdoc cref="IInstitutionDetailService"/>
public sealed class InstitutionDetailService : IInstitutionDetailService
{
    public const int HistoryPageSize = 50;

    // The Reference Data sets are stateless: the same projections and grids the Institutions, Programs and Channels pages use.
    private static readonly InstitutionSet Institutions = new();
    private static readonly ProgramSet Programs = new();
    private static readonly ChannelSet Channels = new();

    private readonly IInstitutionRepository _institutions;
    private readonly IReferenceDataRepository _data;
    private readonly IReferenceRepository _reference;
    private readonly IOfferFileRepository _offers;
    private readonly IClaimRepository _claims;
    private readonly IGridQueryExecutor _query;
    private readonly IGridService _grid;
    private readonly ICurrentUser _currentUser;

    public InstitutionDetailService(
        IInstitutionRepository institutions,
        IReferenceDataRepository data,
        IReferenceRepository reference,
        IOfferFileRepository offers,
        IClaimRepository claims,
        IGridQueryExecutor query,
        IGridService grid,
        ICurrentUser currentUser)
    {
        _institutions = institutions;
        _data = data;
        _reference = reference;
        _offers = offers;
        _claims = claims;
        _query = query;
        _grid = grid;
        _currentUser = currentUser;
    }

    public async Task<ServiceResult<InstitutionDetailDto>> GetAsync(Guid institutionId, CancellationToken cancellationToken)
    {
        if (!ConsoleCaller.IsStaff(_currentUser))
        {
            return ServiceResult<InstitutionDetailDto>.NotFound();
        }

        var found = await _query.ToListAsync(Institutions.Rows(_data).Where(i => i.Id == institutionId).Take(1), cancellationToken);
        if (found.Count == 0)
        {
            return ServiceResult<InstitutionDetailDto>.NotFound();
        }

        var institution = found[0];
        var code = institution.Code;

        // One active channel per college; without one, an inactive one shows so staff see why nothing is sent (the id keeps the pick stable).
        var channels = await _query.ToListAsync(
            Channels.Rows(_data)
                .Where(c => c.InstitutionCode == code)
                .OrderByDescending(c => c.IsActive)
                .ThenByDescending(c => c.Id)
                .Take(1),
            cancellationToken);

        var counts = await _institutions.GetCountsAsync(institutionId, cancellationToken);
        var termId = await _reference.FindCurrentTermIdAsync(cancellationToken);
        var term = termId is { } current ? await _institutions.GetTermFiguresAsync(institutionId, current, cancellationToken) : null;

        return ServiceResult<InstitutionDetailDto>.Ok(new InstitutionDetailDto
        {
            Institution = institution,
            Channel = channels.Count == 0 ? null : channels[0],
            Counts = counts,
            CurrentTerm = term,
        });
    }

    public async Task<ServiceResult<GridResult<ProgramRefDto>>> GetProgramsAsync(Guid institutionId, GridQuery query, CancellationToken cancellationToken) =>
        await VisibleCodeAsync(institutionId, cancellationToken) is { } code
            ? await _grid.PageAsync(Programs.Grid, ProgramsOf(code), query, cancellationToken)
            : ServiceResult<GridResult<ProgramRefDto>>.NotFound();

    public async Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetProgramValuesAsync(Guid institutionId, GridValuesQuery query, CancellationToken cancellationToken) =>
        await VisibleCodeAsync(institutionId, cancellationToken) is { } code
            ? await _grid.ValuesAsync(Programs.Grid, ProgramsOf(code), query, cancellationToken)
            : ServiceResult<IReadOnlyList<ColumnValueDto>>.NotFound();

    public async Task<ServiceResult<GridFile>> ExportProgramsAsync(Guid institutionId, GridExportQuery query, CancellationToken cancellationToken) =>
        await VisibleCodeAsync(institutionId, cancellationToken) is { } code
            ? await _grid.ExportAsync(Programs.Grid, ProgramsOf(code), query, cancellationToken)
            : ServiceResult<GridFile>.NotFound();

    public async Task<ServiceResult<GridResult<ConsoleOfferRowDto>>> GetOffersAsync(Guid institutionId, GridQuery query, CancellationToken cancellationToken) =>
        await VisibleCodeAsync(institutionId, cancellationToken) is { } code
            ? await _grid.PageAsync(OfferFileGrids.Offers, OffersOf(code), query, cancellationToken)
            : ServiceResult<GridResult<ConsoleOfferRowDto>>.NotFound();

    public async Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetOfferValuesAsync(Guid institutionId, GridValuesQuery query, CancellationToken cancellationToken) =>
        await VisibleCodeAsync(institutionId, cancellationToken) is { } code
            ? await _grid.ValuesAsync(OfferFileGrids.Offers, OffersOf(code), query, cancellationToken)
            : ServiceResult<IReadOnlyList<ColumnValueDto>>.NotFound();

    public async Task<ServiceResult<GridFile>> ExportOffersAsync(Guid institutionId, GridExportQuery query, CancellationToken cancellationToken) =>
        await VisibleCodeAsync(institutionId, cancellationToken) is { } code
            ? await _grid.ExportAsync(OfferFileGrids.Offers, OffersOf(code), query, cancellationToken)
            : ServiceResult<GridFile>.NotFound();

    public async Task<ServiceResult<GridResult<ClaimListRowDto>>> GetClaimsAsync(Guid institutionId, GridQuery query, CancellationToken cancellationToken) =>
        await VisibleCodeAsync(institutionId, cancellationToken) is not null
            ? await _grid.PageAsync(ConsoleClaimService.Grid, ClaimsOf(institutionId), query, cancellationToken)
            : ServiceResult<GridResult<ClaimListRowDto>>.NotFound();

    public async Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetClaimValuesAsync(Guid institutionId, GridValuesQuery query, CancellationToken cancellationToken) =>
        await VisibleCodeAsync(institutionId, cancellationToken) is not null
            ? await _grid.ValuesAsync(ConsoleClaimService.Grid, ClaimsOf(institutionId), query, cancellationToken)
            : ServiceResult<IReadOnlyList<ColumnValueDto>>.NotFound();

    public async Task<ServiceResult<GridFile>> ExportClaimsAsync(Guid institutionId, GridExportQuery query, CancellationToken cancellationToken) =>
        await VisibleCodeAsync(institutionId, cancellationToken) is not null
            ? await _grid.ExportAsync(ConsoleClaimService.Grid, ClaimsOf(institutionId), query, cancellationToken)
            : ServiceResult<GridFile>.NotFound();

    public async Task<ServiceResult<Paged<AuditEntryDto>>> GetHistoryAsync(Guid institutionId, int page, CancellationToken cancellationToken) =>
        await VisibleCodeAsync(institutionId, cancellationToken) is not null
            ? ServiceResult<Paged<AuditEntryDto>>.Ok(
                await _institutions.GetHistoryAsync(institutionId, Math.Max(page, 1), HistoryPageSize, cancellationToken))
            : ServiceResult<Paged<AuditEntryDto>>.NotFound();

    /// <summary>The college's code when the caller is DHE staff and the college exists; null otherwise (a 404).</summary>
    private async Task<string?> VisibleCodeAsync(Guid institutionId, CancellationToken cancellationToken) =>
        ConsoleCaller.IsStaff(_currentUser) ? await _institutions.FindCodeAsync(institutionId, cancellationToken) : null;

    private IQueryable<ProgramRefDto> ProgramsOf(string code) => Programs.Rows(_data).Where(p => p.InstitutionCode == code);

    private IQueryable<ConsoleOfferGridSource> OffersOf(string code) => _offers.OfferGridRows().Where(o => o.InstitutionCode == code);

    private IQueryable<ClaimGridSource> ClaimsOf(Guid institutionId) => _claims.GridRows().Where(c => c.InstitutionId == institutionId);
}
