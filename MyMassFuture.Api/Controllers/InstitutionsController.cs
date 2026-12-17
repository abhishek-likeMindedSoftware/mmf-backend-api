using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Institutions;
using MyMassFuture.Shared.DTOs.OfferFiles;
using MyMassFuture.Shared.DTOs.Reference;

namespace MyMassFuture.Api.Controllers;

/// <summary>
/// The Institution detail page (DHE_CONSOLE_PLAN.md section 8.3 "Institution detail"). DHE staff only; read-only: the college,
/// its programs and channel change through the Reference Data endpoints, its claim questions through the claim forms.
/// </summary>
[Route("api/console/institutions")]
[Authorize(Policy = PolicyConstants.Staff)]
public sealed class InstitutionsController : ApiControllerBase
{
    private readonly IInstitutionDetailService _institutions;

    public InstitutionsController(IInstitutionDetailService institutions)
    {
        _institutions = institutions;
    }

    /// <summary>The college, its delivery channel, the tab counts and the current term's figures.</summary>
    [HttpGet("{id:guid}")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<InstitutionDetailDto>>> Get(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _institutions.GetAsync(id, cancellationToken));

    /// <summary>The college's programs as a grid (the Programs reference grid's fields).</summary>
    [HttpGet("{id:guid}/programs")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<GridResult<ProgramRefDto>>>> Programs(Guid id, [FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _institutions.GetProgramsAsync(id, query, cancellationToken));

    [HttpGet("{id:guid}/programs/values")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> ProgramValues(
        Guid id, [FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _institutions.GetProgramValuesAsync(id, query, cancellationToken));

    [HttpGet("{id:guid}/programs/export")]
    [Authorize(Policy = PolicyConstants.Staff)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> ExportPrograms(Guid id, [FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _institutions.ExportProgramsAsync(id, query, cancellationToken));

    /// <summary>The college's offers as a grid (the Offers grid's fields).</summary>
    [HttpGet("{id:guid}/offers")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<GridResult<ConsoleOfferRowDto>>>> Offers(Guid id, [FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _institutions.GetOffersAsync(id, query, cancellationToken));

    [HttpGet("{id:guid}/offers/values")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> OfferValues(
        Guid id, [FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _institutions.GetOfferValuesAsync(id, query, cancellationToken));

    [HttpGet("{id:guid}/offers/export")]
    [Authorize(Policy = PolicyConstants.Staff)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> ExportOffers(Guid id, [FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _institutions.ExportOffersAsync(id, query, cancellationToken));

    /// <summary>The college's submitted claims as a grid (the Claims grid's fields).</summary>
    [HttpGet("{id:guid}/claims")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<GridResult<ClaimListRowDto>>>> Claims(Guid id, [FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _institutions.GetClaimsAsync(id, query, cancellationToken));

    [HttpGet("{id:guid}/claims/values")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> ClaimValues(
        Guid id, [FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _institutions.GetClaimValuesAsync(id, query, cancellationToken));

    [HttpGet("{id:guid}/claims/export")]
    [Authorize(Policy = PolicyConstants.Staff)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> ExportClaims(Guid id, [FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _institutions.ExportClaimsAsync(id, query, cancellationToken));

    /// <summary>One page of the changes to the college, its programs and its delivery channels (50 a page, newest first).</summary>
    [HttpGet("{id:guid}/history")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<Paged<AuditEntryDto>>>> History(Guid id, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
        FromResult(await _institutions.GetHistoryAsync(id, page, cancellationToken));
}
