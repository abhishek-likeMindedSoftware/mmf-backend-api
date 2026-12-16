using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Reports;

namespace MyMassFuture.Api.Controllers;

/// <summary>The standard reports (DHE_CONSOLE_PLAN.md section 8.3 "Reports"): DHE staff, and college users for their own college.</summary>
[Route("api/console/reports")]
[Authorize(Policy = PolicyConstants.ConsoleUser)]
public sealed class ReportsController : ApiControllerBase
{
    private readonly IReportService _reports;

    public ReportsController(IReportService reports)
    {
        _reports = reports;
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<ReportListDto>>> List(CancellationToken cancellationToken) =>
        FromResult(await _reports.ListAsync(cancellationToken));

    /// <summary>The report as JSON, or as a CSV or Excel download when <c>format</c> asks for one.</summary>
    [HttpGet("{code}")]
    [ProducesResponseType(typeof(ApiResponse<ReportResultDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult> Run(string code, [FromQuery] ReportQuery query, CancellationToken cancellationToken) =>
        ReportFormats.IsFile(query.Format)
            ? FromFile(await _reports.ExportAsync(code, query, cancellationToken))
            : FromResult(await _reports.RunAsync(code, query, cancellationToken)).Result!;
}
