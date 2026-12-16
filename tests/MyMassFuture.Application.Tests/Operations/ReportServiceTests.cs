using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Services.Reports;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Reports;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>
/// The standard reports (DHE_CONSOLE_PLAN.md section 8.3 "Reports") over the demo seed with deliveries: all six for DHE staff,
/// the three college reports for Dana and only for Salem State, filter validation and the audited download.
/// </summary>
public sealed class ReportServiceTests : IDisposable
{
    private const string SalemState = "SSU";

    private static readonly string[] AllCodes =
    [
        ReportCodes.Participation, ReportCodes.OffersByInstitution, ReportCodes.ClaimsActivity,
        ReportCodes.InstitutionActivity, ReportCodes.OfferFileStatus, ReportCodes.ExceptionsAging,
    ];

    private static readonly string[] CollegeCodes = [ReportCodes.OffersByInstitution, ReportCodes.ClaimsActivity, ReportCodes.InstitutionActivity];

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Staff_list_and_run_all_six_reports_and_every_row_has_every_column()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var luis = await _host.LuisAsync();

        var list = (await _host.Reports(luis, s => s.ListAsync(default))).Data!;
        list.Standard.Select(r => r.Code).Should().Equal(AllCodes);

        foreach (var code in AllCodes)
        {
            var result = await _host.Reports(luis, s => s.RunAsync(code, new ReportQuery(), default));
            result.Success.Should().BeTrue(code);
            var report = result.Data!;
            report.Code.Should().Be(code);
            report.Columns.Should().NotBeEmpty();
            report.Rows.Should().OnlyContain(row => report.Columns.All(c => row.ContainsKey(c.Key)), code);
        }
    }

    [Fact]
    public async Task Participation_counts_students_with_active_offers_by_district()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var expected = await _host.Query(db => db.Offers
            .Where(o => o.Term.IsCurrent && o.Status != OfferStatus.Superseded && o.Status != OfferStatus.Withdrawn)
            .Select(o => o.StudentId).Distinct().CountAsync());

        var report = (await _host.Reports(await _host.ErinAsync(), s => s.RunAsync(ReportCodes.Participation, new ReportQuery(), default))).Data!;

        report.Totals!["students"].Should().Be(expected).And.BeGreaterThan(0);
        report.Rows.Sum(r => (int)r["students"]!).Should().Be(expected);
        report.Rows.Select(r => (string)r["district"]!).Should().OnlyHaveUniqueItems();
        report.AppliedFilters.Should().ContainKey("term");
        report.Chart!.XKey.Should().Be("district");
    }

    [Fact]
    public async Task Offers_by_institution_counts_by_status_and_filters_by_college()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var erin = await _host.ErinAsync();
        var claimed = await _host.Query(db => db.Offers.CountAsync(o => o.Term.IsCurrent && o.Status == OfferStatus.Claimed));
        var salemAvailable = await _host.Query(db => db.Offers
            .CountAsync(o => o.Term.IsCurrent && o.Institution.Code == SalemState && o.Status == OfferStatus.Available));

        var all = (await _host.Reports(erin, s => s.RunAsync(ReportCodes.OffersByInstitution, new ReportQuery(), default))).Data!;
        all.Totals!["claimed"].Should().Be(claimed);
        all.Filters.Select(f => f.Key).Should().Contain(["term", "institution", "segment"]);

        var salem = (await _host.Reports(erin, s => s.RunAsync(ReportCodes.OffersByInstitution, new ReportQuery { Institution = SalemState }, default))).Data!;
        var row = salem.Rows.Should().ContainSingle().Which;
        row["available"].Should().Be(salemAvailable);
        salem.AppliedFilters["institution"].Should().Be(SalemState);
    }

    [Fact]
    public async Task Claims_activity_has_a_row_per_day_and_matches_the_claims_submitted_in_the_range()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var today = _host.Db.Clock.EasternToday;
        var from = today.AddDays(1 - ReportService.DefaultDays);
        var fromUtc = EasternTime.StartOfDayUtc(from);
        var toUtc = EasternTime.EndOfDayUtc(today);
        var expected = await _host.Query(db => db.Claims.CountAsync(c => c.SubmittedAt != null && c.SubmittedAt >= fromUtc && c.SubmittedAt <= toUtc));

        var report = (await _host.Reports(await _host.LuisAsync(), s => s.RunAsync(ReportCodes.ClaimsActivity, new ReportQuery(), default))).Data!;

        report.Rows.Should().HaveCount(ReportService.DefaultDays);
        report.Rows[0]["date"].Should().Be(from);
        report.Rows[^1]["date"].Should().Be(today);
        report.Totals!["submitted"].Should().Be(expected);
        report.AppliedFilters["from"].Should().Be(from.ToString("yyyy-MM-dd"));

        var week = (await _host.Reports(await _host.LuisAsync(), s => s.RunAsync(
            ReportCodes.ClaimsActivity, new ReportQuery { From = today.AddDays(-6).ToString("yyyy-MM-dd"), To = today.ToString("yyyy-MM-dd") }, default))).Data!;
        week.Rows.Should().HaveCount(7);
    }

    [Fact]
    public async Task Institution_activity_matches_the_submitted_claims_by_status()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var submitted = await _host.Query(db => db.Claims.CountAsync(c => c.Term.IsCurrent && c.SubmittedAt != null));
        var delivered = await _host.Query(db => db.Claims.CountAsync(c => c.Term.IsCurrent && c.SubmittedAt != null && c.Status == ClaimStatus.Delivered));

        var report = (await _host.Reports(await _host.ErinAsync(), s => s.RunAsync(ReportCodes.InstitutionActivity, new ReportQuery(), default))).Data!;

        report.Totals!["claims"].Should().Be(submitted).And.BeGreaterThan(0);
        report.Totals["delivered"].Should().Be(delivered);
    }

    [Fact]
    public async Task Offer_file_status_and_exceptions_aging_list_what_the_seed_holds()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var luis = await _host.LuisAsync();
        var files = await _host.Query(db => db.OfferFiles.CountAsync(f => f.Term.IsCurrent));
        var open = await _host.Query(db => db.WorkQueueItems.CountAsync(w => w.Status != WorkItemStatus.Resolved));

        var fileReport = (await _host.Reports(luis, s => s.RunAsync(ReportCodes.OfferFileStatus, new ReportQuery(), default))).Data!;
        fileReport.Rows.Should().HaveCount(files);
        fileReport.Totals.Should().BeNull();
        fileReport.Chart.Should().BeNull();

        var aging = (await _host.Reports(luis, s => s.RunAsync(ReportCodes.ExceptionsAging, new ReportQuery(), default))).Data!;
        aging.Rows.Should().HaveCount(Enum.GetValues<WorkItemType>().Length);
        aging.Totals!["open"].Should().Be(open);
        (aging.Totals["age0to2"] + aging.Totals["age3to7"] + aging.Totals["age8to14"] + aging.Totals["age15Plus"]).Should().Be(open);
    }

    [Fact]
    public async Task A_college_user_gets_the_three_college_reports_for_their_own_college_only()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var dana = await _host.InstitutionUserAsync();

        var list = (await _host.Reports(dana, s => s.ListAsync(default))).Data!;
        list.Standard.Select(r => r.Code).Should().Equal(CollegeCodes);

        foreach (var code in AllCodes.Except(CollegeCodes))
        {
            (await _host.Reports(dana, s => s.RunAsync(code, new ReportQuery(), default))).ErrorCode.Should().Be(ErrorCodes.NotFound, code);
        }

        // Another college in the query is ignored: the scope comes from the token.
        var offers = (await _host.Reports(dana, s => s.RunAsync(
            ReportCodes.OffersByInstitution, new ReportQuery { Institution = "UMA" }, default))).Data!;
        offers.Rows.Should().ContainSingle().Which["institution"].Should().Be(
            await _host.Query(db => db.Institutions.Where(i => i.Code == SalemState).Select(i => i.ShortName).SingleAsync()));
        offers.Filters.Select(f => f.Key).Should().NotContain(["institution", "segment"]);
        offers.AppliedFilters.Should().NotContainKey("institution");

        var salemClaims = await _host.Query(db => db.Claims.CountAsync(c => c.Term.IsCurrent && c.SubmittedAt != null && c.Institution.Code == SalemState));
        var activity = (await _host.Reports(dana, s => s.RunAsync(ReportCodes.InstitutionActivity, new ReportQuery(), default))).Data!;
        activity.Totals!["claims"].Should().Be(salemClaims);
    }

    [Fact]
    public async Task Students_and_college_users_without_a_college_are_forbidden_and_unknown_reports_are_not_found()
    {
        await _host.SeedAsync();
        var noCollege = await _host.InstitutionUserAsync();
        noCollege.InstitutionId = null;

        (await _host.Reports(FakeCurrentUser.Student(Guid.NewGuid()), s => s.ListAsync(default))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
        (await _host.Reports(noCollege, s => s.RunAsync(ReportCodes.ClaimsActivity, new ReportQuery(), default))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
        (await _host.Reports(await _host.ErinAsync(), s => s.RunAsync("no-such-report", new ReportQuery(), default))).ErrorCode.Should().Be(ErrorCodes.NotFound);
    }

    [Theory]
    [InlineData("2026-12-10", "2026-12-01", null, null, null, null, "to")]
    [InlineData("2025-01-01", "2026-12-01", null, null, null, null, "from")]
    [InlineData("12/01/2026", null, null, null, null, null, "from")]
    [InlineData(null, null, "Space", null, null, null, "segment")]
    [InlineData(null, null, "1", null, null, null, "segment")]
    [InlineData(null, null, null, "Lost", null, null, "status")]
    [InlineData(null, null, null, null, "NOPE", null, "institution")]
    [InlineData(null, null, null, null, null, "1999-FA", "term")]
    public async Task Bad_filters_are_refused_with_the_field_named(
        string? from, string? to, string? segment, string? status, string? institution, string? term, string field)
    {
        await _host.SeedAsync();
        var query = new ReportQuery { From = from, To = to, Segment = segment, Status = status, Institution = institution, Term = term };

        var result = await _host.Reports(await _host.ErinAsync(), s => s.RunAsync(ReportCodes.InstitutionActivity, query, default));

        result.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        result.Errors.Should().ContainKey(field);
    }

    [Fact]
    public async Task A_file_format_on_the_json_endpoint_and_json_on_the_download_are_refused()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();

        (await _host.Reports(erin, s => s.RunAsync(ReportCodes.ClaimsActivity, new ReportQuery { Format = ReportFormats.Csv }, default)))
            .Errors.Should().ContainKey("format");
        (await _host.Reports(erin, s => s.ExportAsync(ReportCodes.ClaimsActivity, new ReportQuery { Format = ReportFormats.Json }, default)))
            .Errors.Should().ContainKey("format");
    }

    [Fact]
    public async Task A_download_is_a_named_file_and_writes_one_audit_row()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var erin = await _host.ErinAsync();
        var today = _host.Db.Clock.EasternToday.ToString("yyyy-MM-dd");

        var csv = await _host.Reports(erin, s => s.ExportAsync(ReportCodes.OffersByInstitution, new ReportQuery { Format = ReportFormats.Csv }, default));
        csv.Success.Should().BeTrue();
        csv.Data!.FileName.Should().Be($"{ReportCodes.OffersByInstitution}-{today}.csv");
        csv.Data.Content.Should().NotBeEmpty();

        var xlsx = await _host.Reports(erin, s => s.ExportAsync(ReportCodes.ExceptionsAging, new ReportQuery { Format = "XLSX" }, default));
        xlsx.Data!.FileName.Should().EndWith(".xlsx");

        var rows = await _host.Query(db => db.AuditLogs.Where(a => a.Action == ReportService.ExportedAction).ToListAsync());
        rows.Select(r => r.FieldName).Should().BeEquivalentTo([ReportCodes.OffersByInstitution, ReportCodes.ExceptionsAging]);
        var offers = rows.Single(r => r.FieldName == ReportCodes.OffersByInstitution);
        offers.EntityName.Should().Be(ReportService.AuditEntityName);
        offers.NewValue.Should().Contain("format=csv").And.Contain("term=");
    }

    [Fact]
    public async Task A_college_user_cannot_download_a_staff_report()
    {
        await _host.SeedAsync();
        var dana = await _host.InstitutionUserAsync();

        (await _host.Reports(dana, s => s.ExportAsync(ReportCodes.Participation, new ReportQuery { Format = ReportFormats.Csv }, default)))
            .ErrorCode.Should().Be(ErrorCodes.NotFound);
        (await _host.Query(db => db.AuditLogs.CountAsync(a => a.Action == ReportService.ExportedAction))).Should().Be(0);
    }
}
