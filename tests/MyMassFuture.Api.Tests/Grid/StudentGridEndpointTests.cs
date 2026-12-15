using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Api.Tests.Grid;

/// <summary>
/// Who may use the grid endpoints (DHE_CONSOLE_PLAN.md section 8.1): the Students grid is for DHE staff; the
/// templates grid for every console role. Exports download a file and write a <c>Grid.Exported</c> audit row.
/// </summary>
public sealed class StudentGridEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Students = "/api/console/students";
    private const string Templates = "/api/console/profile-templates";

    private readonly AuthApiFactory _factory;

    public StudentGridEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData(RoleConstants.SuperAdministrator)]
    [InlineData(RoleConstants.ProgramAdministrator)]
    [InlineData(RoleConstants.OperationsAnalyst)]
    [InlineData(RoleConstants.ReadOnly)]
    public async Task Staff_open_the_students_grid(string role)
    {
        await SeedAsync();
        var token = TestTokens.Staff(role);

        var list = await Send($"{Students}?pageSize=10&sort=lastName:asc&filter=linkStatus:in:NotLinked|LinkedByDhe&q=a", token);
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        var data = (await Body(list)).GetProperty("data");
        data.GetProperty("pageSize").GetInt32().Should().Be(10);
        data.TryGetProperty("groups", out _).Should().BeTrue();

        (await Send($"{Students}/values?field=linkStatus", token)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Institution_users_get_403_and_anonymous_callers_401()
    {
        var college = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });

        foreach (var url in new[] { Students, $"{Students}/values?field=linkStatus", $"{Students}/export" })
        {
            (await Send(url, college)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await Send(url, token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await Send(url, TestTokens.Student())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task An_invalid_grid_query_is_a_400_naming_the_field()
    {
        var response = await Send($"{Students}?filter=nope:eq:x", TestTokens.Staff());

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await Body(response);
        body.GetProperty("errorCode").GetString().Should().Be(ErrorCodes.ValidationFailed);
        body.GetProperty("data").GetProperty("errors").TryGetProperty("nope", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Export_downloads_a_file_and_writes_an_audit_row()
    {
        await SeedAsync();

        var response = await Send($"{Students}/export?format=csv&columns=lastName,linkStatus&filter=linkStatus:eq:LinkedByDhe", TestTokens.Staff());

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");
        response.Content.Headers.ContentDisposition!.FileNameStar.Should().MatchRegex(@"^students-\d{4}-\d{2}-\d{2}\.csv$");
        (await response.Content.ReadAsStringAsync()).Should().Contain("Last name,Link status").And.Contain("Linked by dhe");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MyMassFutureDbContext>();
        var audit = await db.AuditLogs.AsNoTracking()
            .Where(a => a.Action == "Grid.Exported" && a.FieldName == "students")
            .OrderByDescending(a => a.OccurredAt)
            .FirstAsync();
        audit.NewValue.Should().Contain("filter=linkStatus:eq:LinkedByDhe").And.Contain("format=csv");
    }

    [Fact]
    public async Task The_templates_grid_has_values_and_export_for_console_users()
    {
        await _factory.SeedAsync(_ => 0);
        var analyst = TestTokens.Staff(RoleConstants.OperationsAnalyst);

        (await Send($"{Templates}?sort=name:asc&filter=status:in:Draft|Published", analyst)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send($"{Templates}/values?field=status", analyst)).StatusCode.Should().Be(HttpStatusCode.OK);
        var export = await Send($"{Templates}/export?format=xlsx", analyst);
        export.StatusCode.Should().Be(HttpStatusCode.OK);
        export.Content.Headers.ContentType!.MediaType.Should().Be("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
    }

    private Task SeedAsync() => _factory.SeedAsync(seeder =>
    {
        if (seeder.Context.Students.Any(s => s.Sasid == "1077770001"))
        {
            return 0;
        }

        seeder.AddStudent(null, LinkStatus.LinkedByDhe, sasid: "1077770001");
        seeder.AddStudent(null, LinkStatus.NotLinked, sasid: "1077770002");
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
