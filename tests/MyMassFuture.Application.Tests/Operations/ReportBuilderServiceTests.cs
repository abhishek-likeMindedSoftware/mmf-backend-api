using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Application.Services.Reports;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Reports;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>
/// The report builder (DHE_CONSOLE_PLAN.md section 8.3 "Report builder") over the demo seed with deliveries: datasets by role,
/// grouped counts and sums that match the database, pivot columns, filters, the checks and their error codes, and college scope.
/// </summary>
public sealed class ReportBuilderServiceTests : IDisposable
{
    private const string SalemState = "SSU";

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private static ReportBuilderQuery Claims(params string[] rows) => new()
    {
        Dataset = ReportDatasets.Claims,
        Rows = [.. rows],
        Values = [new ReportValueDef { Aggregate = ReportAggregates.Count }],
    };

    [Fact]
    public async Task Each_role_gets_the_datasets_its_grids_allow()
    {
        await _host.SeedAsync();

        static async Task<string[]> NamesAsync(OperationsTestHost host, FakeCurrentUser user) =>
            (await host.Builder(user, s => s.GetDatasetsAsync(default))).Data!.Select(d => d.Dataset).ToArray();

        (await NamesAsync(_host, await _host.LuisAsync())).Should().Equal(
            ReportDatasets.Students, ReportDatasets.Offers, ReportDatasets.Claims, ReportDatasets.Deliveries, ReportDatasets.WorkItems);
        (await NamesAsync(_host, await _host.ReadOnlyAsync())).Should().Equal(
            ReportDatasets.Students, ReportDatasets.Offers, ReportDatasets.Claims, ReportDatasets.Deliveries);
        (await NamesAsync(_host, await _host.InstitutionUserAsync())).Should().Equal(ReportDatasets.Claims, ReportDatasets.Deliveries);
        (await _host.Builder(FakeCurrentUser.Student(Guid.NewGuid()), s => s.GetDatasetsAsync(default))).ErrorCode.Should().Be(ErrorCodes.Forbidden);

        var offers = (await _host.Builder(await _host.ErinAsync(), s => s.GetDatasetsAsync(default))).Data!.Single(d => d.Dataset == ReportDatasets.Offers);
        offers.Fields.Single(f => f.Key == "estimatedNetCost").Should().Match<DatasetFieldDto>(f => f.Type == ReportFieldTypes.Money && f.Aggregatable && !f.Groupable);
        offers.Fields.Single(f => f.Key == "status").Options.Should().Contain(o => o.Code == nameof(OfferStatus.Claimed));
    }

    [Fact]
    public async Task Claims_by_college_and_status_match_the_database_with_a_column_per_status()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var expected = await _host.Query(db => db.Claims.Where(c => c.SubmittedAt != null)
            .GroupBy(c => new { c.Institution.ShortName, c.Status }).Select(g => new { g.Key.ShortName, g.Key.Status, Count = g.Count() }).ToListAsync());
        expected.Should().NotBeEmpty();

        var query = Claims("institution");
        query.Columns = ["status"];
        query.ChartType = ReportChartTypes.StackedBar;
        var report = (await _host.Builder(await _host.ErinAsync(), s => s.QueryAsync(query, default))).Data!;

        report.Code.Should().Be("builder:Claims");
        report.Rows.Should().HaveCount(expected.Select(e => e.ShortName).Distinct().Count());
        report.Totals!.Values.Sum().Should().Be(expected.Sum(e => e.Count));
        report.Truncated.Should().BeFalse();
        report.Chart!.Series.Should().HaveCount(report.Columns.Count - 1);

        var first = expected.OrderBy(e => e.ShortName, StringComparer.OrdinalIgnoreCase).First();
        var statusColumn = report.Columns.Single(c => c.Label == GridLabels.LabelOf(first.Status));
        var row = report.Rows.Single(r => (string)r["institution"]! == first.ShortName);
        row[statusColumn.Key].Should().Be(first.Count);
        report.Rows.Select(r => (string)r["institution"]!).Should().BeInAscendingOrder(StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Offers_sum_and_average_the_estimated_cost_over_a_filtered_segment()
    {
        await _host.SeedAsync();
        var costs = await _host.Query(db => db.Offers
            .Where(o => o.Institution.Segment == InstitutionSegment.UMass)
            .Select(o => o.Cost == null ? 0 : o.Cost.EstimatedNetCost)
            .ToListAsync());
        costs.Should().NotBeEmpty();

        var query = new ReportBuilderQuery
        {
            Dataset = ReportDatasets.Offers,
            Rows = ["institution.segment"],
            Values =
            [
                new ReportValueDef { Aggregate = ReportAggregates.Count },
                new ReportValueDef { Field = "estimatedNetCost", Aggregate = ReportAggregates.Sum },
                new ReportValueDef { Field = "estimatedNetCost", Aggregate = ReportAggregates.Avg },
            ],
            Filters = [new ReportFilterRule { Field = "institution.segment", Op = ReportFilterOps.Eq, Values = [nameof(InstitutionSegment.UMass)] }],
        };
        var report = (await _host.Builder(await _host.LuisAsync(), s => s.QueryAsync(query, default))).Data!;

        var row = report.Rows.Should().ContainSingle().Which;
        row["institution.segment"].Should().Be(GridLabels.LabelOf(InstitutionSegment.UMass));
        row["v0"].Should().Be(costs.Count);
        Convert.ToDecimal(row["v1"]).Should().Be(costs.Sum());
        row["v2"].Should().Be(Math.Round((decimal)costs.Average(), 1, MidpointRounding.AwayFromZero));
        report.Columns.Single(c => c.Key == "v1").Type.Should().Be(ReportColumnTypes.Money);
        report.Columns.Single(c => c.Key == "v1").Label.Should().StartWith("Sum of ");
        report.Totals!.Keys.Should().BeEquivalentTo(["v0", "v1"]);
        report.AppliedFilters["institution.segment"].Should().Be("eq UMass");
        report.Chart.Should().BeNull();
    }

    [Fact]
    public async Task In_and_between_filters_narrow_the_rows()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var luis = await _host.LuisAsync();
        var delivered = await _host.Query(db => db.Claims.CountAsync(c => c.SubmittedAt != null
            && (c.Status == ClaimStatus.Delivered || c.Status == ClaimStatus.Acknowledged)));

        var byStatus = Claims("status");
        byStatus.Filters = [new ReportFilterRule { Field = "status", Op = ReportFilterOps.In, Values = [nameof(ClaimStatus.Delivered), nameof(ClaimStatus.Acknowledged)] }];
        var report = (await _host.Builder(luis, s => s.QueryAsync(byStatus, default))).Data!;
        report.Totals!["v0"].Should().Be(delivered);
        report.Rows.Select(r => r["status"]).Should().OnlyContain(s => (string)s! == "Delivered" || (string)s! == "Acknowledged");

        var nothing = Claims("status");
        nothing.Filters = [new ReportFilterRule { Field = "submittedAt", Op = ReportFilterOps.Between, Values = ["1990-01-01", "1990-12-31"] }];
        (await _host.Builder(luis, s => s.QueryAsync(nothing, default))).Data!.Rows.Should().BeEmpty();
    }

    /// <summary>A query with one mistake, named by the part the error is keyed on (and a case number).</summary>
    private static ReportBuilderQuery Bad(int number) => number switch
    {
        1 => new ReportBuilderQuery { Dataset = "Payroll", Rows = ["status"] },
        2 => new ReportBuilderQuery { Dataset = ReportDatasets.Claims },
        3 => new ReportBuilderQuery { Dataset = ReportDatasets.Claims, Rows = ["status", "institution", "program"], Columns = ["housing"] },
        4 => new ReportBuilderQuery { Dataset = ReportDatasets.Claims, Rows = ["status"], Columns = ["status"] },
        5 => new ReportBuilderQuery { Dataset = ReportDatasets.Claims, Rows = ["status"], Values = [new ReportValueDef { Aggregate = "median" }] },
        6 => new ReportBuilderQuery { Dataset = ReportDatasets.Claims, Rows = ["status"], ChartType = "pie" },
        7 => Filtered(new ReportFilterRule { Field = "status", Op = "like", Values = ["x"] }),
        8 => Filtered(new ReportFilterRule { Field = "status", Op = ReportFilterOps.Between, Values = ["x"] }),
        _ => Filtered(new ReportFilterRule { Field = "status", Op = ReportFilterOps.Eq, Values = ["Lost"] }),
    };

    private static ReportBuilderQuery Filtered(ReportFilterRule rule) =>
        new() { Dataset = ReportDatasets.Claims, Rows = ["status"], Filters = [rule] };

    [Theory]
    [InlineData(1, "dataset")]
    [InlineData(2, "rows")]
    [InlineData(3, "columns")]
    [InlineData(4, "columns")]
    [InlineData(5, "values")]
    [InlineData(6, "chartType")]
    [InlineData(7, "filters")]
    [InlineData(8, "filters")]
    [InlineData(9, "filters")]
    public async Task Bad_queries_are_refused_with_the_part_named(int number, string key)
    {
        await _host.SeedAsync();

        var result = await _host.Builder(await _host.ErinAsync(), s => s.QueryAsync(Bad(number), default));

        result.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        result.Errors.Should().ContainKey(key);
    }

    [Fact]
    public async Task Fields_the_dataset_does_not_offer_are_REPORT_FIELD_UNKNOWN()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();

        // A field that is not offered (SASIDs and names never are), and a sum over a field that is not a number.
        (await _host.Builder(erin, s => s.QueryAsync(Claims("sasidLast4"), default))).ErrorCode.Should().Be(ErrorCodes.ReportFieldUnknown);
        var sumStatus = Claims("institution");
        sumStatus.Values = [new ReportValueDef { Field = "status", Aggregate = ReportAggregates.Sum }];
        (await _host.Builder(erin, s => s.QueryAsync(sumStatus, default))).ErrorCode.Should().Be(ErrorCodes.ReportFieldUnknown);
        var filterUnknown = Claims("status");
        filterUnknown.Filters = [new ReportFilterRule { Field = "studentLastName", Op = ReportFilterOps.Eq, Values = ["Santos"] }];
        (await _host.Builder(erin, s => s.QueryAsync(filterUnknown, default))).ErrorCode.Should().Be(ErrorCodes.ReportFieldUnknown);
    }

    [Fact]
    public async Task Too_many_pivot_columns_are_REPORT_TOO_MANY_GROUPS()
    {
        await _host.SeedAsync();
        var programs = await _host.Query(db => db.Offers.Where(o => o.Program != null).Select(o => o.Program!.Name).Distinct().CountAsync());
        programs.Should().BeGreaterThan(8, "the seed needs enough programs for 5 values to pass 40 pivot columns");

        var query = new ReportBuilderQuery
        {
            Dataset = ReportDatasets.Offers,
            Rows = ["institution.segment"],
            Columns = ["programName"],
            Values =
            [
                new ReportValueDef { Aggregate = ReportAggregates.Count },
                new ReportValueDef { Field = "estimatedNetCost", Aggregate = ReportAggregates.Sum },
                new ReportValueDef { Field = "estimatedNetCost", Aggregate = ReportAggregates.Avg },
                new ReportValueDef { Field = "estimatedNetCost", Aggregate = ReportAggregates.Min },
                new ReportValueDef { Field = "estimatedNetCost", Aggregate = ReportAggregates.Max },
            ],
        };

        (await _host.Builder(await _host.ErinAsync(), s => s.QueryAsync(query, default))).ErrorCode.Should().Be(ErrorCodes.ReportTooManyGroups);
    }

    [Fact]
    public async Task A_college_user_builds_on_their_own_claims_only_and_other_datasets_are_not_found()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var dana = await _host.InstitutionUserAsync();
        var salemClaims = await _host.Query(db => db.Claims.CountAsync(c => c.SubmittedAt != null && c.Institution.Code == SalemState));

        var report = (await _host.Builder(dana, s => s.QueryAsync(Claims("institution"), default))).Data!;
        report.Rows.Should().HaveCountLessThanOrEqualTo(1);
        report.Totals!["v0"].Should().Be(salemClaims);

        var students = new ReportBuilderQuery { Dataset = ReportDatasets.Students, Rows = ["district"] };
        (await _host.Builder(dana, s => s.QueryAsync(students, default))).ErrorCode.Should().Be(ErrorCodes.NotFound);
        var workItems = new ReportBuilderQuery { Dataset = ReportDatasets.WorkItems, Rows = ["type"] };
        (await _host.Builder(await _host.ReadOnlyAsync(), s => s.QueryAsync(workItems, default))).ErrorCode.Should().Be(ErrorCodes.NotFound);
    }

    [Fact]
    public async Task Students_group_by_two_fields_and_dates_group_by_day()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var students = await _host.Query(db => db.Students.CountAsync());

        var byTwo = new ReportBuilderQuery { Dataset = ReportDatasets.Students, Rows = ["district", "linkStatus"], ChartType = ReportChartTypes.Bar };
        var report = (await _host.Builder(luis, s => s.QueryAsync(byTwo, default))).Data!;
        report.Totals!["v0"].Should().Be(students);
        report.Chart.Should().BeNull("a chart needs exactly one row field");

        var byDay = new ReportBuilderQuery { Dataset = ReportDatasets.WorkItems, Rows = ["createdAt"] };
        var days = (await _host.Builder(luis, s => s.QueryAsync(byDay, default))).Data!;
        days.Columns[0].Type.Should().Be(ReportColumnTypes.Date);
        days.Rows.Select(r => (string?)r["createdAt"]).Should().OnlyContain(d => d == null || d.Length == 10);
        days.Totals!["v0"].Should().Be(await _host.Query(db => db.WorkQueueItems.CountAsync()));
    }

    [Fact]
    public async Task A_download_is_a_file_and_writes_one_audit_row()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var erin = await _host.ErinAsync();

        var file = await _host.Builder(erin, s => s.ExportAsync(Claims("status"), ReportFormats.Csv, default));
        file.Success.Should().BeTrue();
        file.Data!.FileName.Should().StartWith("report-builder-claims-").And.EndWith(".csv");
        (await _host.Builder(erin, s => s.ExportAsync(Claims("status"), "pdf", default))).Errors.Should().ContainKey("format");

        var audit = await _host.Query(db => db.AuditLogs.SingleAsync(a => a.Action == ReportService.ExportedAction));
        audit.FieldName.Should().Be("builder:Claims");
        audit.NewValue.Should().Contain("format=csv");
    }
}
