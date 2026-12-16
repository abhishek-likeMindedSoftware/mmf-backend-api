using System.Net;
using System.Net.Http.Headers;
using System.Text;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Operations;

/// <summary>
/// Who may use the C6 Deliveries endpoints (DHE_CONSOLE_PLAN.md section 8.3): DHE staff and college users read, staff operators
/// resend, and only college users acknowledge. Students and anonymous callers get nothing.
/// </summary>
public sealed class DeliveryEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Deliveries = "/api/console/deliveries";
    private const string Reason = "{\"reason\":\"The college fixed its endpoint today.\"}";

    private readonly AuthApiFactory _factory;

    public DeliveryEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    public static TheoryData<string> StaffReaders =>
        [RoleConstants.SuperAdministrator, RoleConstants.ProgramAdministrator, RoleConstants.OperationsAnalyst, RoleConstants.ReadOnly];

    private static string College() => TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
        new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });

    [Theory]
    [MemberData(nameof(StaffReaders))]
    public async Task Dhe_staff_read_deliveries(string role)
    {
        await _factory.SeedAsync(_ => 0);
        var token = TestTokens.Staff(role);

        foreach (var url in new[] { Deliveries, $"{Deliveries}/values?field=status" })
        {
            (await Send(HttpMethod.Get, url, token)).StatusCode.Should().Be(HttpStatusCode.OK, url);
        }

        (await Send(HttpMethod.Get, $"{Deliveries}/{Guid.NewGuid()}", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_college_user_reads_and_acknowledges_but_never_resends()
    {
        await _factory.SeedAsync(_ => 0);
        var college = College();

        (await Send(HttpMethod.Get, Deliveries, college)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, $"{Deliveries}/{Guid.NewGuid()}", college)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Post, $"{Deliveries}/acknowledge", college, $"{{\"ids\":[\"{Guid.NewGuid()}\"]}}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Post, $"{Deliveries}/acknowledge", college, "{\"ids\":[]}")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Send(HttpMethod.Post, $"{Deliveries}/{Guid.NewGuid()}/resend", college, Reason)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Resend_is_for_staff_operators_and_acknowledge_for_college_users()
    {
        await _factory.SeedAsync(_ => 0);
        var id = Guid.NewGuid();

        (await Send(HttpMethod.Post, $"{Deliveries}/{id}/resend", TestTokens.Staff(RoleConstants.OperationsAnalyst), Reason)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Post, $"{Deliveries}/{id}/resend", TestTokens.Staff(RoleConstants.ReadOnly), Reason)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        foreach (var role in new[] { RoleConstants.ProgramAdministrator, RoleConstants.OperationsAnalyst, RoleConstants.ReadOnly })
        {
            (await Send(HttpMethod.Post, $"{Deliveries}/acknowledge", TestTokens.Staff(role), $"{{\"ids\":[\"{id}\"]}}"))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden, role);
        }
    }

    [Fact]
    public async Task Students_get_403_and_anonymous_callers_401()
    {
        var id = Guid.NewGuid();
        var calls = new (HttpMethod Method, string Url)[]
        {
            (HttpMethod.Get, Deliveries), (HttpMethod.Get, $"{Deliveries}/values?field=status"), (HttpMethod.Get, $"{Deliveries}/export?format=csv"),
            (HttpMethod.Get, $"{Deliveries}/{id}"), (HttpMethod.Post, $"{Deliveries}/{id}/resend"), (HttpMethod.Post, $"{Deliveries}/acknowledge"),
        };

        foreach (var (method, url) in calls)
        {
            (await Send(method, url, TestTokens.Student(), "{}")).StatusCode.Should().Be(HttpStatusCode.Forbidden, $"{method} {url}");
            (await Send(method, url, token: null, "{}")).StatusCode.Should().Be(HttpStatusCode.Unauthorized, $"{method} {url}");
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
