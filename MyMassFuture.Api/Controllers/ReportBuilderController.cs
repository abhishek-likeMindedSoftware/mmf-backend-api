using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Reports;

namespace MyMassFuture.Api.Controllers;

/// <summary>
/// The report builder and saved reports (DHE_CONSOLE_PLAN.md section 8.3 "Report builder"): every console role; the API decides
/// which datasets each caller may use and scopes college users to their college.
/// </summary>
[Route("api/console")]
[Authorize(Policy = PolicyConstants.ConsoleUser)]
public sealed class ReportBuilderController : ApiControllerBase
{
    private readonly IReportBuilderService _builder;
    private readonly ISavedReportService _saved;

    public ReportBuilderController(IReportBuilderService builder, ISavedReportService saved)
    {
        _builder = builder;
        _saved = saved;
    }

    [HttpGet("report-builder/datasets")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<DatasetDto>>>> Datasets(CancellationToken cancellationToken) =>
        FromResult(await _builder.GetDatasetsAsync(cancellationToken));

    /// <summary>Runs a definition as JSON, or as a CSV or Excel download when <c>format</c> asks for one.</summary>
    [HttpPost("report-builder/query")]
    [ProducesResponseType(typeof(ApiResponse<ReportBuilderResultDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult> Query([FromBody] ReportBuilderQuery query, [FromQuery] string? format, CancellationToken cancellationToken)
    {
        if (ReportFormats.IsFile(format)) return FromFile(await _builder.ExportAsync(query, format, cancellationToken));
        if (!string.IsNullOrWhiteSpace(format) && !string.Equals(format.Trim(), ReportFormats.Json, StringComparison.OrdinalIgnoreCase))
        {
            return FromResult(ServiceResult<ReportBuilderResultDto>.ValidationFailed(
                new Dictionary<string, string[]> { ["format"] = ["Choose json, csv or xlsx."] })).Result!;
        }

        return FromResult(await _builder.QueryAsync(query, cancellationToken)).Result!;
    }

    [HttpGet("saved-reports/{id:guid}")]
    public async Task<ActionResult<ApiResponse<SavedReportDto>>> Get(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _saved.GetAsync(id, cancellationToken));

    [HttpPost("saved-reports")]
    public async Task<ActionResult<ApiResponse<SavedReportDto>>> Create([FromBody] SaveReportRequest request, CancellationToken cancellationToken) =>
        FromResult(await _saved.CreateAsync(request, cancellationToken), HttpStatusCode.Created);

    [HttpPut("saved-reports/{id:guid}")]
    public async Task<ActionResult<ApiResponse<SavedReportDto>>> Update(Guid id, [FromBody] SaveReportRequest request, CancellationToken cancellationToken) =>
        FromResult(await _saved.UpdateAsync(id, request, cancellationToken));

    [HttpDelete("saved-reports/{id:guid}")]
    public async Task<ActionResult<ApiResponse<object>>> Delete(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _saved.DeleteAsync(id, cancellationToken));
}
