using System.Linq.Expressions;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Claims;
using MyMassFuture.Application.Models.Deliveries;
using MyMassFuture.Application.Models.OfferFiles;
using MyMassFuture.Application.Models.Students;
using MyMassFuture.Application.Models.WorkItems;
using MyMassFuture.Application.Services.Claims;
using MyMassFuture.Application.Services.Deliveries;
using MyMassFuture.Application.Services.OfferFiles;
using MyMassFuture.Application.Services.Students;
using MyMassFuture.Application.Services.WorkItems;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.DTOs.Deliveries;
using MyMassFuture.Shared.DTOs.OfferFiles;
using MyMassFuture.Shared.DTOs.Reports;
using MyMassFuture.Shared.DTOs.Students;
using MyMassFuture.Shared.DTOs.WorkItems;

namespace MyMassFuture.Application.Services.Reports.Builder;

/// <summary>
/// The five report builder datasets (DHE_CONSOLE_PLAN.md section 8.3 "Report builder"), each over the console grid of the same
/// name with that grid's access rule and college scope: Students and Offers for DHE staff, Claims and Deliveries for DHE staff
/// and college users (their own college), Work items for Program Administrators and Operations Analysts. The fields are the
/// ones worth grouping on: no names or SASIDs, and no values computed by a subquery (SQL Server cannot group or sum those).
/// </summary>
public sealed class ReportDatasetCatalog
{
    private readonly IReadOnlyList<IReportDataset> _datasets;

    public ReportDatasetCatalog(
        IStudentRepository students, IOfferFileRepository offers, IClaimRepository claims, IDeliveryRepository deliveries,
        IWorkItemRepository workItems, IClock clock)
    {
        _datasets =
        [
            new ReportDataset<StudentGridSource, StudentRowDto>(
                ReportDatasets.Students, "Students", StudentGridService.Grid,
                user => ConsoleCaller.IsStaff(user) ? students.GridRows() : null,
                new("highSchool"), new("district"), new("classYear"), new("linkStatus")),
            new ReportDataset<ConsoleOfferGridSource, ConsoleOfferRowDto>(
                ReportDatasets.Offers, "Offers", OfferFileGrids.Offers,
                user => ConsoleCaller.IsStaff(user) ? offers.OfferGridRows() : null,
                new("institution.code"), new("institution.segment"), new("programName"), new("term.code"), new("offerType"), new("status"),
                new("fileVersion"), new("issuedAt"), new("estimatedNetCost", Group: false, Aggregate: true, Type: ReportFieldTypes.Money)),
            new ReportDataset<ClaimGridSource, ClaimListRowDto>(
                ReportDatasets.Claims, "Claims", ConsoleClaimService.Grid,
                user => Scoped(user, claims.GridRows(), college => c => c.InstitutionId == college),
                new("highSchool"), new("institution"), new("program"), new("housing"), new("status"), new("submittedAt")),
            new ReportDataset<DeliveryGridSource, DeliveryRowDto>(
                ReportDatasets.Deliveries, "Deliveries", DeliveryService.Grid,
                user => Scoped(user, deliveries.GridRows(), college => d => d.InstitutionId == college),
                new("action"), new("institution"), new("channelType"), new("status"), new("program"), new("housing"), new("createdAt"),
                new("acknowledgedAt"), new("attemptCount", Aggregate: true)),
            new ReportDataset<WorkItemGridSource, WorkItemRowDto>(
                ReportDatasets.WorkItems, "Work items", WorkItemService.Grid,
                user => ConsoleCaller.IsStaffOperator(user) ? workItems.GridRows(clock.EasternToday) : null,
                new("type"), new("priority"), new("status"), new("assignedTo.displayName"), new("dueDate"), new("isOverdue"), new("createdAt"),
                new("resolvedAt")),
        ];
    }

    internal IReadOnlyList<IReportDataset> All => _datasets;

    internal IReportDataset? Find(string? name) =>
        _datasets.FirstOrDefault(d => string.Equals(d.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The dataset when the caller may use it; null when it does not exist or is not open to them.</summary>
    internal IReportDataset? FindFor(string? name, ICurrentUser user) => Find(name) is { } dataset && dataset.IsOpenTo(user) ? dataset : null;

    /// <summary>Every row for DHE staff, a college user's own college only, nothing for anyone else.</summary>
    private static IQueryable<T>? Scoped<T>(ICurrentUser user, IQueryable<T> rows, Func<Guid, Expression<Func<T, bool>>> ofCollege)
    {
        if (ConsoleCaller.IsStaff(user)) return rows;
        return ConsoleCaller.InstitutionScope(user) is { } college && college != Guid.Empty ? rows.Where(ofCollege(college)) : null;
    }
}
