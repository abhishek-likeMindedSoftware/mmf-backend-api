using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Demo;

namespace MyMassFuture.Api.Tests.Operations;

/// <summary>
/// Who may use the Demo menu (<c>/api/console/outbox</c>, <c>/api/console/demo/reset</c>): Program Administrators and Operations
/// Analysts open the outbox, only Program Administrators reset. Read-only staff and college users get 403, students and preview
/// tokens 403, anonymous callers 401; with demo features off every route is 404.
/// </summary>
public sealed class DemoEndpointTests : IClassFixture<AuthApiFactory>, IClassFixture<DemoOffApiFactory>
{
    private const string Outbox = "/api/console/outbox";
    private const string Reset = "/api/console/demo/reset";

    private readonly AuthApiFactory _factory;
    private readonly DemoOffApiFactory _demoOff;

    public DemoEndpointTests(AuthApiFactory factory, DemoOffApiFactory demoOff)
    {
        _factory = factory;
        _demoOff = demoOff;
    }

    [Theory]
    [InlineData(RoleConstants.ProgramAdministrator)]
    [InlineData(RoleConstants.OperationsAnalyst)]
    public async Task Operators_open_the_outbox(string role)
    {
        await _factory.SeedAsync(_ => 0);
        var token = TestTokens.Staff(role);

        (await Send(_factory, HttpMethod.Get, Outbox, token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(_factory, HttpMethod.Get, $"{Outbox}/values?field=channel", token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(_factory, HttpMethod.Get, $"{Outbox}/export?format=csv", token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(_factory, HttpMethod.Get, $"{Outbox}/{Guid.NewGuid()}", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Only_a_program_administrator_resets_and_the_state_is_checked()
    {
        await _factory.SeedAsync(_ => 0);
        var admin = TestTokens.Staff(RoleConstants.ProgramAdministrator);

        (await Send(_factory, HttpMethod.Post, Reset, admin, new ResetDemoRequest { MayaState = "sometimes" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Send(_factory, HttpMethod.Post, Reset, admin, new ResetDemoRequest { MayaState = ResetDemoRequest.Fresh })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(_factory, HttpMethod.Post, Reset, TestTokens.Staff(RoleConstants.OperationsAnalyst), new ResetDemoRequest { MayaState = ResetDemoRequest.Fresh }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Read_only_staff_college_users_students_and_preview_tokens_get_403_and_anonymous_callers_401()
    {
        var college = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });
        var tokens = new[] { TestTokens.Staff(RoleConstants.ReadOnly), college, TestTokens.Student(), TestTokens.Preview(Guid.NewGuid()) };
        var calls = new (HttpMethod Method, string Url, object? Body)[]
        {
            (HttpMethod.Get, Outbox, null),
            (HttpMethod.Get, $"{Outbox}/{Guid.NewGuid()}", null),
            (HttpMethod.Post, Reset, new ResetDemoRequest { MayaState = ResetDemoRequest.Fresh }),
        };

        foreach (var (method, url, body) in calls)
        {
            foreach (var token in tokens)
            {
                (await Send(_factory, method, url, token, body)).StatusCode.Should().Be(HttpStatusCode.Forbidden, $"{method} {url}");
            }

            (await Send(_factory, method, url, token: null, body)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, $"{method} {url}");
        }
    }

    [Fact]
    public async Task With_demo_features_off_every_route_is_not_found()
    {
        await _demoOff.SeedAsync(_ => 0);

        (await Send(_demoOff, HttpMethod.Get, Outbox, TestTokens.Staff(RoleConstants.OperationsAnalyst))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(_demoOff, HttpMethod.Post, Reset, TestTokens.Staff(RoleConstants.ProgramAdministrator), new ResetDemoRequest { MayaState = ResetDemoRequest.Fresh }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static async Task<HttpResponseMessage> Send(AuthApiFactory factory, HttpMethod method, string url, string? token, object? body = null)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(method, url);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType());
        }

        return await client.SendAsync(request);
    }
}
