using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Api.Controllers;

/// <summary>Profile corrections (DHE_CONSOLE_PLAN.md section 8.3): Program Administrators and Operations Analysts review students' requests.</summary>
[Route("api/console/corrections")]
[Authorize(Policy = PolicyConstants.StaffOperator)]
public sealed class CorrectionsController : ApiControllerBase
{
    private readonly ICorrectionService _corrections;

    public CorrectionsController(ICorrectionService corrections)
    {
        _corrections = corrections;
    }

    [HttpGet]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<GridResult<CorrectionDto>>>> List([FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _corrections.GetPageAsync(query, cancellationToken));

    /// <summary>The distinct values of one column, for its filter checklist.</summary>
    [HttpGet("values")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> Values([FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _corrections.GetValuesAsync(query, cancellationToken));

    /// <summary>Every matching request as CSV or XLSX (at most 50,000 rows; audited).</summary>
    [HttpGet("export")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> Export([FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _corrections.ExportAsync(query, cancellationToken));

    [HttpPost("{id:guid}/approve")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<CorrectionDto>>> Approve(Guid id, [FromBody] ResolveCorrectionRequest request, CancellationToken cancellationToken) =>
        FromResult(await _corrections.ApproveAsync(id, request, cancellationToken));

    [HttpPost("{id:guid}/reject")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<CorrectionDto>>> Reject(Guid id, [FromBody] ResolveCorrectionRequest request, CancellationToken cancellationToken) =>
        FromResult(await _corrections.RejectAsync(id, request, cancellationToken));
}
