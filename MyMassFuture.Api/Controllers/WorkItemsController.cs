using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.WorkItems;

namespace MyMassFuture.Api.Controllers;

/// <summary>The Work queue (DHE_CONSOLE_PLAN.md section 8.3 "Work queue"). Program Administrators and Operations Analysts.</summary>
[Route("api/console/work-items")]
[Authorize(Policy = PolicyConstants.StaffOperator)]
public sealed class WorkItemsController : ApiControllerBase
{
    private readonly IWorkItemService _items;

    public WorkItemsController(IWorkItemService items)
    {
        _items = items;
    }

    [HttpGet]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<GridResult<WorkItemRowDto>>>> List([FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _items.GetPageAsync(query, cancellationToken));

    [HttpGet("values")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> Values([FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _items.GetValuesAsync(query, cancellationToken));

    [HttpGet("export")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> Export([FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _items.ExportAsync(query, cancellationToken));

    /// <summary>Open items in all, by type, assigned to the caller and overdue (the chips and the menu badge).</summary>
    [HttpGet("counts")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<WorkItemCountsDto>>> Counts(CancellationToken cancellationToken) =>
        FromResult(await _items.GetCountsAsync(cancellationToken));

    [HttpGet("{id:guid}")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<WorkItemDetailDto>>> Get(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _items.GetAsync(id, cancellationToken));

    [HttpPost("assign")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<WorkItemRowDto>>>> Assign([FromBody] AssignWorkItemsRequest request, CancellationToken cancellationToken) =>
        FromResult(await _items.AssignAsync(request, cancellationToken));

    [HttpPost("{id:guid}/resolve")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<WorkItemDetailDto>>> Resolve(Guid id, [FromBody] ResolveWorkItemRequest request, CancellationToken cancellationToken) =>
        FromResult(await _items.ResolveAsync(id, request, cancellationToken));
}
