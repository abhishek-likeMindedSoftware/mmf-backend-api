using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Deliveries;
using MyMassFuture.Shared.DTOs.Grid;

namespace MyMassFuture.Api.Controllers;

/// <summary>
/// The console Deliveries pages (DHE_CONSOLE_PLAN.md section 8.3): every delivery for DHE staff, a college's own deliveries
/// for its user (the scope comes from the token). Staff operators resend; the college acknowledges.
/// </summary>
[Route("api/console/deliveries")]
[Authorize(Policy = PolicyConstants.DeliveryReader)]
public sealed class DeliveriesController : ApiControllerBase
{
    private readonly IDeliveryService _deliveries;

    public DeliveriesController(IDeliveryService deliveries)
    {
        _deliveries = deliveries;
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<GridResult<DeliveryRowDto>>>> List([FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _deliveries.GetPageAsync(query, cancellationToken));

    [HttpGet("values")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> Values([FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _deliveries.GetValuesAsync(query, cancellationToken));

    [HttpGet("export")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> Export([FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _deliveries.ExportAsync(query, cancellationToken));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ApiResponse<DeliveryDetailDto>>> Get(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _deliveries.GetAsync(id, cancellationToken));

    /// <summary>Sends the same payload again as a new attempt (Program Administrators and Operations Analysts, with a reason).</summary>
    [HttpPost("{id:guid}/resend")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<DeliveryDetailDto>>> Resend(Guid id, [FromBody] ReasonRequest request, CancellationToken cancellationToken) =>
        FromResult(await _deliveries.ResendAsync(id, request, cancellationToken));

    /// <summary>The college confirms it received these deliveries (college users only).</summary>
    [HttpPost("acknowledge")]
    [Authorize(Policy = PolicyConstants.InstitutionUser)]
    public async Task<ActionResult<ApiResponse<AcknowledgeResultDto>>> Acknowledge([FromBody] AcknowledgeDeliveriesRequest request, CancellationToken cancellationToken) =>
        FromResult(await _deliveries.AcknowledgeAsync(request, cancellationToken));
}
