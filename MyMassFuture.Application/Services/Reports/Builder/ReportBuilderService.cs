using System.Globalization;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Reports;

namespace MyMassFuture.Application.Services.Reports.Builder;

/// <inheritdoc cref="IReportBuilderService"/>
public sealed class ReportBuilderService : IReportBuilderService
{
    /// <summary>The <c>code</c> of a report builder result, and the audit field of its downloads (<c>builder:Claims</c>).</summary>
    public const string CodePrefix = "builder";

    private const string DateFormat = "yyyy-MM-dd";

    private readonly ReportDatasetCatalog _catalog;
    private readonly IGridQueryExecutor _executor;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly IClock _clock;

    public ReportBuilderService(
        ReportDatasetCatalog catalog, IGridQueryExecutor executor, IUnitOfWork unitOfWork, ICurrentUser currentUser, IAuditContext auditContext, IClock clock)
    {
        _catalog = catalog;
        _executor = executor;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _clock = clock;
    }

    public Task<ServiceResult<IReadOnlyList<DatasetDto>>> GetDatasetsAsync(CancellationToken cancellationToken)
    {
        var open = _catalog.All.Where(d => d.IsOpenTo(_currentUser)).Select(d => d.Describe()).ToList();
        return Task.FromResult(open.Count == 0
            ? ServiceResult<IReadOnlyList<DatasetDto>>.Forbidden()
            : ServiceResult<IReadOnlyList<DatasetDto>>.Ok(open));
    }

    public Task<ServiceResult<ReportBuilderResultDto>> QueryAsync(ReportBuilderQuery query, CancellationToken cancellationToken) =>
        RunAsync(query, cancellationToken);

    public async Task<ServiceResult<GridFile>> ExportAsync(ReportBuilderQuery query, string? format, CancellationToken cancellationToken)
    {
        GridExportFormat fileFormat;
        switch (format?.Trim().ToLowerInvariant())
        {
            case ReportFormats.Csv:
                fileFormat = GridExportFormat.Csv;
                break;
            case ReportFormats.Xlsx:
                fileFormat = GridExportFormat.Xlsx;
                break;
            default:
                return ServiceResult<GridFile>.ValidationFailed(new Dictionary<string, string[]> { ["format"] = ["Choose csv or xlsx."] });
        }

        var run = await RunAsync(query, cancellationToken);
        if (!run.Success || run.Data is not { } report) return ServiceResult<GridFile>.FailedFrom(run);

        var rows = report.Rows.Select(row => (IReadOnlyList<object?>)report.Columns.Select(c => row.GetValueOrDefault(c.Key)).ToList()).ToList();
        var content = GridFileWriter.WriteTable(fileFormat, report.Name, report.Columns.Select(c => c.Label).ToList(), rows);
        _auditContext.AddAction(
            ReportService.ExportedAction, ReportService.AuditEntityName, Guid.Empty, fieldName: report.Code,
            newValue: $"{rows.Count} rows; format={GridFileWriter.Extension(fileFormat)}; "
                + string.Join("; ", report.AppliedFilters.Select(f => $"{f.Key} {f.Value}")));
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var name = $"report-{report.Code.Replace(':', '-')}-{_clock.EasternToday.ToString(DateFormat, CultureInfo.InvariantCulture)}.{GridFileWriter.Extension(fileFormat)}";
        return ServiceResult<GridFile>.Ok(new GridFile(name.ToLowerInvariant(), GridFileWriter.ContentType(fileFormat), content));
    }

    private async Task<ServiceResult<ReportBuilderResultDto>> RunAsync(ReportBuilderQuery? query, CancellationToken cancellationToken)
    {
        var tidy = ReportDefinitions.Normalize(query);
        if (!_catalog.All.Any(d => d.IsOpenTo(_currentUser))) return ServiceResult<ReportBuilderResultDto>.Forbidden();

        // A dataset the caller may not use is "not found" for them, as a record outside their scope is.
        var dataset = _catalog.Find(tidy.Dataset);
        if (dataset is null)
        {
            return ServiceResult<ReportBuilderResultDto>.ValidationFailed(
                new Dictionary<string, string[]> { ["dataset"] = ["Choose Students, Offers, Claims, Deliveries or WorkItems."] });
        }

        if (!dataset.IsOpenTo(_currentUser)) return ServiceResult<ReportBuilderResultDto>.NotFound("We could not find that dataset.");
        if (dataset.Check(tidy) is { } problem) return ServiceResult<ReportBuilderResultDto>.FailedFrom(problem);

        var run = await dataset.RunAsync(tidy, _currentUser, _executor, cancellationToken);
        if (!run.Success || run.Data is not { } table) return ServiceResult<ReportBuilderResultDto>.FailedFrom(run);

        return ServiceResult<ReportBuilderResultDto>.Ok(new ReportBuilderResultDto(
            $"{CodePrefix}:{dataset.Name}", $"{dataset.Label} report", _clock.UtcNow, [], table.Applied, table.Chart, table.Columns, table.Rows,
            table.Totals, table.RowCount, table.Truncated));
    }
}
