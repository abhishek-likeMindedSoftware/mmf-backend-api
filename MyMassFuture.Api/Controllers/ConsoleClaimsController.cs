using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;

namespace MyMassFuture.Api.Controllers;

/// <summary>
/// The console Claims pages: every submitted claim for DHE staff, a college's own claims for its user (the scope comes from the token).
/// The college confirms it has a claim.
/// </summary>
[Route("api/console/claims")]
[Authorize(Policy = PolicyConstants.DeliveryReader)]
public sealed class ConsoleClaimsController : ApiControllerBase
{
    private readonly IConsoleClaimService _claims;

    public ConsoleClaimsController(IConsoleClaimService claims)
    {
        _claims = claims;
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<GridResult<ClaimListRowDto>>>> List([FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _claims.GetPageAsync(query, cancellationToken));

    [HttpGet("values")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> Values([FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _claims.GetValuesAsync(query, cancellationToken));

    [HttpGet("export")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> Export([FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _claims.ExportAsync(query, cancellationToken));

    [HttpGet("{claimNumber}")]
    public async Task<ActionResult<ApiResponse<ConsoleClaimDetailDto>>> Get(string claimNumber, CancellationToken cancellationToken) =>
        FromResult(await _claims.GetAsync(claimNumber, cancellationToken));

    /// <summary>The college confirms it has the claim (college users only).</summary>
    [HttpPost("{claimNumber}/acknowledge")]
    [Authorize(Policy = PolicyConstants.InstitutionUser)]
    public async Task<ActionResult<ApiResponse<ConsoleClaimDetailDto>>> Acknowledge(string claimNumber, CancellationToken cancellationToken) =>
        FromResult(await _claims.AcknowledgeAsync(claimNumber, cancellationToken));

    /// <summary>A Program Administrator withdraws the claim for the student, with a withdraw reason and an audit reason.</summary>
    [HttpPost("{claimNumber}/withdraw")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ConsoleClaimDetailDto>>> Withdraw(
        string claimNumber, [FromBody] WithdrawOnBehalfRequest request, CancellationToken cancellationToken) =>
        FromResult(await _claims.WithdrawAsync(claimNumber, request, cancellationToken));
}
