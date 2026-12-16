using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;

namespace MyMassFuture.Api.Controllers;

/// <summary>Security &gt; Audit Log (DHE_CONSOLE_PLAN.md section 8.3): Program and Super Administrators and Read-only staff.</summary>
[Route("api/console/audit")]
[Authorize(Policy = PolicyConstants.AuditReader)]
public sealed class AuditController : ApiControllerBase
{
    private readonly IAuditService _audit;

    public AuditController(IAuditService audit)
    {
        _audit = audit;
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<GridResult<AuditEntryDto>>>> List([FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _audit.GetPageAsync(query, cancellationToken));

    [HttpGet("values")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> Values([FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _audit.GetValuesAsync(query, cancellationToken));

    [HttpGet("export")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> Export([FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _audit.ExportAsync(query, cancellationToken));
}
