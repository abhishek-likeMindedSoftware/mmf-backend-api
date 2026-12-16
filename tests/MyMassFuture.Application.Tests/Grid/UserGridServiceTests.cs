using FluentAssertions;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Application.Tests.Profiles;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Users;
using MyMassFuture.TestSupport;

namespace MyMassFuture.Application.Tests.Grid;

/// <summary>The Users grid on SQLite: console accounts only, the roles list field, values, search, export and access.</summary>
public sealed class UserGridServiceTests : IDisposable
{
    private static readonly DateTime SignedInAt = new(2027, 3, 1, 15, 0, 0, DateTimeKind.Utc);

    private readonly ProfileTestHost _host = new();

    [Fact]
    public async Task A_page_has_every_account_with_role_names_and_college()
    {
        await SeedAsync();

        var page = (await Page(new GridQuery())).Data!;

        page.TotalCount.Should().Be(5);
        page.Items.Select(u => u.Email).Should().Equal(
            "dana.kim@example.org", "erin.walsh@example.org", "luis.ortega@example.org", "maya.santos@example.org", "old.analyst@example.org");
        var erin = page.Items[1];
        erin.Roles.Should().Equal(new RoleRef(RoleConstants.OperationsAnalyst, "Operations Analyst"), new RoleRef(RoleConstants.ProgramAdministrator, "Program Administrator"));
        erin.Institution.Should().BeNull();
        erin.LastSignInAt.Should().Be(SignedInAt);
        page.Items[0].Institution!.ShortName.Should().Be("Salem State");
        page.Items[3].Roles.Should().Equal(new RoleRef(RoleConstants.Student, "Student"));
        page.Items[4].IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task The_roles_list_field_matches_anyone_holding_the_role()
    {
        await SeedAsync();

        (await Emails(new GridQuery { Filter = ["roles:in:OperationsAnalyst"] }))
            .Should().Equal("erin.walsh@example.org", "luis.ortega@example.org", "old.analyst@example.org");
        (await Emails(new GridQuery { Filter = ["roles:eq:ProgramAdministrator"] })).Should().Equal("erin.walsh@example.org");
        (await Emails(new GridQuery { Filter = ["roles:ne:OperationsAnalyst"] })).Should().Equal("dana.kim@example.org", "maya.santos@example.org");
        (await Emails(new GridQuery { Filter = ["roles:in:Student"] })).Should().Equal("maya.santos@example.org");
        (await Emails(new GridQuery { Filter = ["roles:in:OperationsAnalyst", "isActive:eq:true"] }))
            .Should().Equal("erin.walsh@example.org", "luis.ortega@example.org");
        (await Emails(new GridQuery { Filter = ["institution.code:notnull"] })).Should().Equal("dana.kim@example.org");
        (await Emails(new GridQuery { Filter = ["lastSignInAt:isnull"] }))
            .Should().Equal("dana.kim@example.org", "luis.ortega@example.org", "maya.santos@example.org", "old.analyst@example.org");
    }

    [Theory]
    [InlineData("WALSH")]
    [InlineData("programadmin")]
    public async Task Quick_search_finds_name_email_and_role(string q)
    {
        await SeedAsync();

        (await Emails(new GridQuery { Q = q })).Should().Equal("erin.walsh@example.org");
    }

    [Fact]
    public async Task Roles_cannot_be_sorted_or_grouped()
    {
        await SeedAsync();

        (await Page(new GridQuery { Sort = "roles:asc" })).Kind.Should().Be(ServiceResultKind.Invalid);
        (await Page(new GridQuery { GroupBy = "roles" })).Kind.Should().Be(ServiceResultKind.Invalid);
        (await Page(new GridQuery { Filter = ["roles:gte:A"] })).Kind.Should().Be(ServiceResultKind.Invalid);
    }

    [Fact]
    public async Task Role_values_count_each_role_a_user_holds_ignoring_the_role_filter()
    {
        await SeedAsync();

        var result = await _host.Users(Administrator(), s => s.GetValuesAsync(
            new GridValuesQuery { Field = "roles", Filter = ["roles:in:InstitutionUser", "isActive:eq:true"] }, default));

        result.Data.Should().Equal(
            new ColumnValueDto(RoleConstants.InstitutionUser, "Institution User", 1),
            new ColumnValueDto(RoleConstants.OperationsAnalyst, "Operations Analyst", 2),
            new ColumnValueDto(RoleConstants.ProgramAdministrator, "Program Administrator", 1));
    }

    [Fact]
    public async Task Export_writes_role_names_and_the_college()
    {
        await SeedAsync();

        var result = await _host.Users(Administrator(), s => s.ExportAsync(
            new GridExportQuery { Columns = "displayName,roles,institution.shortName", Filter = ["isActive:eq:true"] }, default));

        result.Data!.FileName.Should().Be("users-2027-03-14.csv");
        System.Text.Encoding.UTF8.GetString(result.Data.Content.AsSpan(3)).Should().Be(
            "Name,Roles,College\r\nDana Kim,Institution User,Salem State\r\nErin Walsh,\"Operations Analyst, Program Administrator\",\r\nLuis Ortega,Operations Analyst,\r\n");
    }

    [Theory]
    [InlineData(RoleConstants.OperationsAnalyst)]
    [InlineData(RoleConstants.ReadOnly)]
    public async Task Only_administrators_open_the_grid(string role)
    {
        await SeedAsync();
        var staff = FakeCurrentUser.Staff("someone@example.org", role);

        (await _host.Users(staff, s => s.GetPageAsync(new GridQuery(), default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.Users(staff, s => s.GetValuesAsync(new GridValuesQuery { Field = "roles" }, default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.Users(staff, s => s.ExportAsync(new GridExportQuery(), default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.Users(ProfileTestHost.Administrator(RoleConstants.SuperAdministrator), s => s.GetPageAsync(new GridQuery(), default)))
            .Success.Should().BeTrue();
    }

    public void Dispose() => _host.Dispose();

    private static FakeCurrentUser Administrator() => ProfileTestHost.Administrator();

    private Task<ServiceResult<GridResult<ConsoleUserDto>>> Page(GridQuery query) =>
        _host.Users(Administrator(), s => s.GetPageAsync(query, default));

    private async Task<IReadOnlyList<string>> Emails(GridQuery query)
    {
        var result = await Page(query);
        result.Success.Should().BeTrue(result.Message);
        return result.Data!.Items.Select(u => u.Email).ToList();
    }

    /// <summary>Erin (two staff roles, signed in), Luis (analyst), Dana (Salem State), an old deactivated analyst, and a registered student (the grid lists portal accounts too).</summary>
    private async Task SeedAsync()
    {
        await using var db = _host.Db.NewContext();
        var seeder = new AccountSeeder(db);
        await seeder.SeedReferenceDataAsync();
        var salem = seeder.AddInstitution();

        var erin = seeder.AddUser("erin.walsh@example.org", RoleConstants.ProgramAdministrator);
        erin.DisplayName = "Erin Walsh";
        erin.LastLoginAt = SignedInAt;
        erin.UserRoles.Add(new Core.Entities.AppUserRole { User = erin, Role = db.AppRoles.Local.Single(r => r.Name == RoleConstants.OperationsAnalyst) });
        seeder.AddUser("luis.ortega@example.org", RoleConstants.OperationsAnalyst).DisplayName = "Luis Ortega";
        seeder.AddUser("dana.kim@example.org", RoleConstants.InstitutionUser, institutionId: salem.Id).DisplayName = "Dana Kim";
        seeder.AddUser("old.analyst@example.org", RoleConstants.OperationsAnalyst, isActive: false).DisplayName = "Old Analyst";
        seeder.AddUser("maya.santos@example.org", RoleConstants.Student).DisplayName = "Maya Santos";
        await db.SaveChangesAsync();
    }
}
