using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Demo;
using MyMassFuture.Shared.DTOs.Grid;

namespace MyMassFuture.Api.Controllers;

/// <summary>
/// The Demo menu (DHE_CONSOLE_PLAN.md section 8.3, "Demo only"): the captured outbox and Reset demo. Every route answers 404 unless
/// demo features are on (Development or Demo with <c>Demo:Enabled</c>).
/// </summary>
[Route("api/console")]
public sealed class ConsoleDemoController : ApiControllerBase
{
    private readonly IDemoService _demo;

    public ConsoleDemoController(IDemoService demo)
    {
        _demo = demo;
    }

    /// <summary>The emails the app sent, newest first; filter by channel with <c>filter=channel:in:Email</c>.</summary>
    [HttpGet("outbox")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<GridResult<OutboxItemDto>>>> Outbox([FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _demo.GetOutboxPageAsync(query, cancellationToken));

    /// <summary>The distinct values of one column, for its filter checklist.</summary>
    [HttpGet("outbox/values")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> OutboxValues([FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _demo.GetOutboxValuesAsync(query, cancellationToken));

    /// <summary>Every matching message as CSV or XLSX (audited).</summary>
    [HttpGet("outbox/export")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> OutboxExport([FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _demo.ExportOutboxAsync(query, cancellationToken));

    [HttpGet("outbox/{id:guid}")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<OutboxItemDto>>> OutboxItem(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _demo.GetOutboxItemAsync(id, cancellationToken));

    /// <summary>Puts the demo personas back to where the demo script starts.</summary>
    [HttpPost("demo/reset")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ResetDemoResultDto>>> Reset([FromBody] ResetDemoRequest request, CancellationToken cancellationToken) =>
        FromResult(await _demo.ResetAsync(request, cancellationToken));
}
