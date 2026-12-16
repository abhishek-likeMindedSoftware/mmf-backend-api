using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Reports;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// The report builder (DHE_CONSOLE_PLAN.md section 8.3 "Report builder"): group a dataset by up to three fields, compute counts
/// and sums for each group, over the caller's rows (a college user's own college only).
/// </summary>
public interface IReportBuilderService
{
    /// <summary>The datasets the caller may use, with their fields.</summary>
    Task<ServiceResult<IReadOnlyList<DatasetDto>>> GetDatasetsAsync(CancellationToken cancellationToken);

    Task<ServiceResult<ReportBuilderResultDto>> QueryAsync(ReportBuilderQuery query, CancellationToken cancellationToken);

    /// <summary>The same result as a CSV or Excel file (<paramref name="format"/> csv or xlsx); audited as <c>Report.Exported</c>.</summary>
    Task<ServiceResult<GridFile>> ExportAsync(ReportBuilderQuery query, string? format, CancellationToken cancellationToken);
}
