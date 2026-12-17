using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.OfferFiles;

namespace MyMassFuture.Api.Controllers;

/// <summary>The console Offers pages (DHE_CONSOLE_PLAN.md section 8.3): every offer for DHE staff; Withdraw for Program Administrators.</summary>
[Route("api/console/offers")]
[Authorize(Policy = PolicyConstants.Staff)]
public sealed class ConsoleOffersController : ApiControllerBase
{
    private readonly IConsoleOfferService _offers;

    public ConsoleOffersController(IConsoleOfferService offers)
    {
        _offers = offers;
    }

    [HttpGet]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<GridResult<ConsoleOfferRowDto>>>> List([FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _offers.GetPageAsync(query, cancellationToken));

    /// <summary>The distinct values of one column, for its filter checklist.</summary>
    [HttpGet("values")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> Values([FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _offers.GetValuesAsync(query, cancellationToken));

    /// <summary>Every matching offer as CSV or XLSX (at most 50,000 rows; audited).</summary>
    [HttpGet("export")]
    [Authorize(Policy = PolicyConstants.Staff)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> Export([FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _offers.ExportAsync(query, cancellationToken));

    /// <summary>Adds one offer by hand to the term's published offer file. Program Administrators only; audited with a reason.</summary>
    [HttpPost]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ConsoleOfferDetailDto>>> Create([FromBody] CreateOfferRequest request, CancellationToken cancellationToken) =>
        FromResult(await _offers.CreateAsync(request, cancellationToken), HttpStatusCode.Created);

    [HttpGet("{id:guid}")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<ConsoleOfferDetailDto>>> Get(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _offers.GetAsync(id, cancellationToken));

    [HttpPost("{id:guid}/withdraw")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ConsoleOfferDetailDto>>> Withdraw(Guid id, [FromBody] ReasonRequest request, CancellationToken cancellationToken) =>
        FromResult(await _offers.WithdrawAsync(id, request, cancellationToken));

    /// <summary>Deletes an offer with its cost and aid (a soft delete). Program Administrators only; audited with a reason.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<object>>> Delete(Guid id, [FromBody] ReasonRequest request, CancellationToken cancellationToken) =>
        FromResult(await _offers.DeleteAsync(id, request, cancellationToken));
}
