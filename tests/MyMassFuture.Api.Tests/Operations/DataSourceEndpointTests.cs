using System.Net;
using System.Net.Http.Headers;
using System.Text;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Operations;

/// <summary>
/// Who may use the C7 Data Sources endpoints (DHE_CONSOLE_PLAN.md section 8.3): staff operators read and run sources, only
/// Program Administrators change mappings. Read-only staff, college users and students get 403; anonymous callers 401.
/// </summary>
public sealed class DataSourceEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string DataSources = "/api/console/data-sources";
    private const string Mappings = "{\"mappings\":[],\"reason\":\"DESE renamed a column this year.\"}";

    private readonly AuthApiFactory _factory;

    public DataSourceEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    public static TheoryData<string> StaffOperators =>
        [RoleConstants.SuperAdministrator, RoleConstants.ProgramAdministrator, RoleConstants.OperationsAnalyst];

    [Theory]
    [MemberData(nameof(StaffOperators))]
    public async Task Staff_operators_read_and_run_sources(string role)
    {
        await _factory.SeedAsync(_ => 0);
        var token = TestTokens.Staff(role);
        var id = Guid.NewGuid();

        (await Send(HttpMethod.Get, DataSources, token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, $"{DataSources}/{id}", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Post, $"{DataSources}/{id}/run", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Only_program_administrators_change_mappings()
    {
        await _factory.SeedAsync(_ => 0);
        var id = Guid.NewGuid();

        (await Send(HttpMethod.Put, $"{DataSources}/{id}/mappings", TestTokens.Staff(RoleConstants.ProgramAdministrator), Mappings))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Put, $"{DataSources}/{id}/mappings", TestTokens.Staff(RoleConstants.SuperAdministrator), Mappings))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Put, $"{DataSources}/{id}/mappings", TestTokens.Staff(RoleConstants.OperationsAnalyst), Mappings))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Read_only_staff_college_users_and_students_get_403_and_anonymous_callers_401()
    {
        var id = Guid.NewGuid();
        var college = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });
        var calls = new (HttpMethod Method, string Url)[]
        {
            (HttpMethod.Get, DataSources), (HttpMethod.Get, $"{DataSources}/{id}"), (HttpMethod.Post, $"{DataSources}/{id}/run"),
            (HttpMethod.Put, $"{DataSources}/{id}/mappings"),
        };

        foreach (var (method, url) in calls)
        {
            foreach (var token in new[] { TestTokens.Staff(RoleConstants.ReadOnly), college, TestTokens.Student() })
            {
                (await Send(method, url, token, Mappings)).StatusCode.Should().Be(HttpStatusCode.Forbidden, $"{method} {url}");
            }

            (await Send(method, url, token: null, Mappings)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, $"{method} {url}");
        }
    }

    private async Task<HttpResponseMessage> Send(HttpMethod method, string url, string? token, string? json = null)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(method, url);
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.SendAsync(request);
    }
}
