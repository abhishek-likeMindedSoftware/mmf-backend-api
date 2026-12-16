using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Reports;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// The standard reports (DHE_CONSOLE_PLAN.md section 8.3 "Reports"). DHE staff run all six over every college; a college user runs
/// Offers by Institution, Claims Activity and Institution Activity for their own college only (the others are not found for them).
/// </summary>
public interface IReportService
{
    /// <summary>The standard reports the caller may run, and their visible saved reports.</summary>
    Task<ServiceResult<ReportListDto>> ListAsync(CancellationToken cancellationToken);

    /// <summary>The report as JSON for the page (<c>format</c> empty or <c>json</c>).</summary>
    Task<ServiceResult<ReportResultDto>> RunAsync(string code, ReportQuery query, CancellationToken cancellationToken);

    /// <summary>The report as a CSV or Excel file (<c>format</c> csv or xlsx); the download is audited (<c>Report.Exported</c>).</summary>
    Task<ServiceResult<GridFile>> ExportAsync(string code, ReportQuery query, CancellationToken cancellationToken);
}
