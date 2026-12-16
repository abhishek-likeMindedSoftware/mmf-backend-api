using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Reports;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>
/// Saved report builder reports (DHE_CONSOLE_PLAN.md section 8.3 "Report builder"): who sees which, owner-only changes, soft
/// delete, the checks on name, roles and definition, and the saved reports on the Reports list.
/// </summary>
public sealed class SavedReportServiceTests : IDisposable
{
    private const string ClaimsByCollege = "Claims by college and status";
    private const string UMassView = "My UMass view";

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private static SaveReportRequest Request(string name, params string[] roles) => new()
    {
        Name = name,
        SharedWithRoles = [.. roles],
        Definition = new ReportBuilderQuery
        {
            Dataset = "claims",
            Rows = ["status"],
            Values = [new ReportValueDef { Aggregate = ReportAggregates.Count }],
            ChartType = ReportChartTypes.Bar,
        },
    };

    [Fact]
    public async Task Erin_sees_both_seeded_reports_staff_see_the_shared_one_and_college_users_neither()
    {
        await _host.SeedAsync();

        var erin = (await _host.Saved(await _host.ErinAsync(), s => s.ListAsync(default))).Data!;
        erin.Select(r => r.Name).Should().Equal(ClaimsByCollege, UMassView);
        erin.Should().OnlyContain(r => r.CanEdit);
        erin.Single(r => r.Name == UMassView).SharedWithRoles.Should().BeEmpty();
        erin.Single(r => r.Name == ClaimsByCollege).Definition.Columns.Should().Equal("status");

        var luis = (await _host.Saved(await _host.LuisAsync(), s => s.ListAsync(default))).Data!;
        var shared = luis.Should().ContainSingle().Which;
        shared.Name.Should().Be(ClaimsByCollege);
        shared.CanEdit.Should().BeFalse();
        shared.Owner.DisplayName.Should().Be("Erin Walsh");

        (await _host.Saved(await _host.InstitutionUserAsync(), s => s.ListAsync(default))).Data!.Should().BeEmpty();
        (await _host.Saved(FakeCurrentUser.Student(Guid.NewGuid()), s => s.ListAsync(default))).ErrorCode.Should().Be(ErrorCodes.Forbidden);

        var reports = (await _host.Reports(await _host.LuisAsync(), s => s.ListAsync(default))).Data!;
        reports.Saved.Select(r => r.Name).Should().Equal(ClaimsByCollege);
    }

    [Fact]
    public async Task The_owner_creates_changes_and_deletes_and_others_cannot()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var erin = await _host.ErinAsync();

        var created = await _host.Saved(luis, s => s.CreateAsync(Request("  Claims by status  "), default));
        created.Success.Should().BeTrue();
        var report = created.Data!;
        report.Name.Should().Be("Claims by status");
        report.Dataset.Should().Be(ReportDatasets.Claims);
        report.CanEdit.Should().BeTrue();
        report.Owner.UserId.Should().Be(luis.UserId!.Value);

        // Private: Erin cannot see it, so it is not found for her.
        (await _host.Saved(erin, s => s.GetAsync(report.Id, default))).ErrorCode.Should().Be(ErrorCodes.NotFound);
        (await _host.Saved(erin, s => s.UpdateAsync(report.Id, Request("Mine now"), default))).ErrorCode.Should().Be(ErrorCodes.NotFound);

        var updated = await _host.Saved(luis, s => s.UpdateAsync(report.Id, Request("Claims by status, shared", RoleConstants.ProgramAdministrator), default));
        updated.Data!.SharedWithRoles.Should().Equal(RoleConstants.ProgramAdministrator);

        // Shared: Erin sees it but cannot change or delete it.
        (await _host.Saved(erin, s => s.GetAsync(report.Id, default))).Data!.CanEdit.Should().BeFalse();
        (await _host.Saved(erin, s => s.UpdateAsync(report.Id, Request("Mine now"), default))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
        (await _host.Saved(erin, s => s.DeleteAsync(report.Id, default))).ErrorCode.Should().Be(ErrorCodes.Forbidden);

        (await _host.Saved(luis, s => s.DeleteAsync(report.Id, default))).Success.Should().BeTrue();
        (await _host.Saved(luis, s => s.GetAsync(report.Id, default))).ErrorCode.Should().Be(ErrorCodes.NotFound);
        (await _host.Query(db => db.SavedReports.IgnoreQueryFilters().SingleAsync(r => r.Id == report.Id))).IsDeleted.Should().BeTrue();
        (await _host.Query(db => db.AuditLogs.AnyAsync(a => a.EntityId == report.Id))).Should().BeTrue();
    }

    [Fact]
    public async Task Name_roles_and_definition_are_checked()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();

        (await _host.Saved(luis, s => s.CreateAsync(Request(" "), default))).Errors.Should().ContainKey("name");
        (await _host.Saved(luis, s => s.CreateAsync(Request(new string('x', 151)), default))).Errors.Should().ContainKey("name");
        (await _host.Saved(luis, s => s.CreateAsync(Request("Shared", "Student"), default))).Errors.Should().ContainKey("sharedWithRoles");

        var unknownField = Request("Bad field");
        unknownField.Definition.Rows = ["sasidLast4"];
        (await _host.Saved(luis, s => s.CreateAsync(unknownField, default))).ErrorCode.Should().Be(ErrorCodes.ReportFieldUnknown);

        var noRows = Request("No rows");
        noRows.Definition.Rows = [];
        (await _host.Saved(luis, s => s.CreateAsync(noRows, default))).Errors.Should().ContainKey("rows");

        (await _host.Query(db => db.SavedReports.CountAsync())).Should().Be(2);
    }

    [Fact]
    public async Task A_college_user_saves_private_reports_on_their_datasets_only()
    {
        await _host.SeedAsync();
        var dana = await _host.InstitutionUserAsync();

        (await _host.Saved(dana, s => s.CreateAsync(Request("Our claims"), default))).Success.Should().BeTrue();
        (await _host.Saved(dana, s => s.CreateAsync(Request("Shared claims", RoleConstants.InstitutionUser), default)))
            .Errors.Should().ContainKey("sharedWithRoles");

        var students = Request("Students");
        students.Definition.Dataset = ReportDatasets.Students;
        students.Definition.Rows = ["district"];
        (await _host.Saved(dana, s => s.CreateAsync(students, default))).Errors.Should().ContainKey("definition.dataset");

        // Erin's Offers report is hers alone, and a college user could not use the Offers dataset anyway.
        var umass = await _host.Query(db => db.SavedReports.Where(r => r.Name == UMassView).Select(r => r.Id).SingleAsync());
        (await _host.Saved(dana, s => s.GetAsync(umass, default))).ErrorCode.Should().Be(ErrorCodes.NotFound);
    }
}
