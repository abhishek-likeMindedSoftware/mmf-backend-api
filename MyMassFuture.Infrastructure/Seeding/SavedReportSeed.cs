using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Services.Reports.Builder;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Reports;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>
/// Erin's two saved report builder reports (DHE_CONSOLE_PLAN.md section 10.1, 06-seed-data.md "Reports"): "Claims by college and
/// status", shared with every staff role, and "My UMass view", private. Runs once, also on a database seeded before saved reports.
/// </summary>
internal static class SavedReportSeed
{
    public const string ClaimsByCollege = "Claims by college and status";
    public const string UMassView = "My UMass view";

    public static async Task<bool> IsNeededAsync(MyMassFutureDbContext db, CancellationToken cancellationToken) =>
        !await db.SavedReports.IgnoreQueryFilters().AnyAsync(cancellationToken);

    public static async Task AddAsync(MyMassFutureDbContext db, CancellationToken cancellationToken)
    {
        var erinEmail = DemoPersonas.All.Single(p => p.Key == "erin").Email;
        var erin = await db.AppUsers.AsNoTracking()
            .Where(u => u.Email == erinEmail)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (erin is not { } ownerId)
        {
            return;
        }

        db.SavedReports.Add(new SavedReport
        {
            Name = ClaimsByCollege,
            Dataset = ReportDatasets.Claims,
            OwnerId = ownerId,
            SharedWithRoles = string.Join(",", RoleConstants.StaffRoles),
            DefinitionJson = ReportDefinitions.ToJson(new ReportBuilderQuery
            {
                Dataset = ReportDatasets.Claims,
                Rows = ["institution"],
                Columns = ["status"],
                Values = [new ReportValueDef { Aggregate = ReportAggregates.Count }],
                ChartType = ReportChartTypes.StackedBar,
            }),
        });
        db.SavedReports.Add(new SavedReport
        {
            Name = UMassView,
            Dataset = ReportDatasets.Offers,
            OwnerId = ownerId,
            DefinitionJson = ReportDefinitions.ToJson(new ReportBuilderQuery
            {
                Dataset = ReportDatasets.Offers,
                Rows = ["institution.code"],
                Columns = ["status"],
                Values = [new ReportValueDef { Aggregate = ReportAggregates.Count }],
                Filters = [new ReportFilterRule { Field = "institution.segment", Op = ReportFilterOps.Eq, Values = [nameof(InstitutionSegment.UMass)] }],
                ChartType = ReportChartTypes.Bar,
            }),
        });
    }
}
