using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Grid;

/// <summary>
/// Who may use the Users grid (DHE_CONSOLE_PLAN.md section 8.3): Program and Super Administrators. Other staff and
/// institution users get 403, anonymous callers 401. Exports download a file and write a <c>Grid.Exported</c> audit row.
/// </summary>
public sealed class UserGridEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Users = "/api/console/users";

    private readonly AuthApiFactory _factory;

    public UserGridEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData(RoleConstants.SuperAdministrator)]
    [InlineData(RoleConstants.ProgramAdministrator)]
    public async Task Administrators_open_the_users_grid_and_filter_by_role(string role)
    {
        await SeedAsync();
        var token = TestTokens.Staff(role);

        var list = await Send($"{Users}?pageSize=25&sort=displayName:asc&filter=roles:in:OperationsAnalyst&q=grid", token);
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        var items = (await Body(list)).GetProperty("data").GetProperty("items");
        items.EnumerateArray().Select(i => i.GetProperty("email").GetString()).Should().Equal("grid.analyst@example.org");
        var roles = items[0].GetProperty("roles");
        roles[0].GetProperty("key").GetString().Should().Be(RoleConstants.OperationsAnalyst);
        roles[0].GetProperty("name").GetString().Should().Be("Operations Analyst");

        var values = await Send($"{Users}/values?field=roles", token);
        values.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Body(values)).GetProperty("data").EnumerateArray()
            .Select(v => v.GetProperty("value").GetString()).Should().Contain(RoleConstants.OperationsAnalyst).And.NotContain(RoleConstants.Student);
    }

    [Theory]
    [InlineData(RoleConstants.OperationsAnalyst)]
    [InlineData(RoleConstants.ReadOnly)]
    [InlineData(RoleConstants.InstitutionUser)]
    public async Task Other_console_roles_get_403(string role)
    {
        var token = role == RoleConstants.InstitutionUser
            ? TestTokens.Create(AppNames.Console, [role], new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() })
            : TestTokens.Staff(role);

        foreach (var url in new[] { Users, $"{Users}/values?field=roles", $"{Users}/export" })
        {
            (await Send(url, token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task Anonymous_callers_get_401_and_students_403()
    {
        foreach (var url in new[] { Users, $"{Users}/values?field=roles", $"{Users}/export" })
        {
            (await Send(url, token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await Send(url, TestTokens.Student())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task Sorting_by_roles_is_a_400_naming_the_field()
    {
        var response = await Send($"{Users}?sort=roles:asc", TestTokens.Staff(RoleConstants.ProgramAdministrator));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await Body(response);
        body.GetProperty("errorCode").GetString().Should().Be(ErrorCodes.ValidationFailed);
        body.GetProperty("data").GetProperty("errors").TryGetProperty("roles", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Export_downloads_a_file_and_writes_an_audit_row()
    {
        await SeedAsync();

        var response = await Send(
            $"{Users}/export?format=csv&columns=email,roles&filter=roles:eq:OperationsAnalyst", TestTokens.Staff(RoleConstants.SuperAdministrator));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");
        response.Content.Headers.ContentDisposition!.FileNameStar.Should().MatchRegex(@"^users-\d{4}-\d{2}-\d{2}\.csv$");
        (await response.Content.ReadAsStringAsync()).Should().Contain("Email,Roles").And.Contain("grid.analyst@example.org,Operations Analyst");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MyMassFutureDbContext>();
        var audit = await db.AuditLogs.AsNoTracking()
            .Where(a => a.Action == "Grid.Exported" && a.FieldName == "users")
            .OrderByDescending(a => a.OccurredAt)
            .FirstAsync();
        audit.NewValue.Should().Contain("filter=roles:eq:OperationsAnalyst").And.Contain("format=csv");
    }

    private Task SeedAsync() => _factory.SeedAsync(seeder =>
    {
        if (!seeder.Context.AppUsers.Any(u => u.Email == "grid.analyst@example.org"))
        {
            seeder.AddUser("grid.analyst@example.org", RoleConstants.OperationsAnalyst);
            seeder.AddUser("grid.student@example.org", RoleConstants.Student);
        }

        return 0;
    });

    private async Task<HttpResponseMessage> Send(string url, string? token)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.SendAsync(request);
    }

    private static async Task<JsonElement> Body(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
}
