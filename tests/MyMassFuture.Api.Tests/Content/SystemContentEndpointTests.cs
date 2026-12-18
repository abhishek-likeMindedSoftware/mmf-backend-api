using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Content;

/// <summary>
/// Who may seed missing system content (<c>POST /api/console/system-content/seed</c>): Super Administrators only. Program
/// Administrators, other staff, college users, students and preview tokens get 403, anonymous callers 401.
/// </summary>
public sealed class SystemContentEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Seed = "/api/console/system-content/seed";

    private readonly AuthApiFactory _factory;

    public SystemContentEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task A_super_administrator_seeds_and_a_second_run_adds_nothing()
    {
        await _factory.SeedAsync(_ => 0);
        var token = TestTokens.Staff(RoleConstants.SuperAdministrator);

        (await Send(token)).StatusCode.Should().Be(HttpStatusCode.OK);
        using var second = await Send(token);

        second.StatusCode.Should().Be(HttpStatusCode.OK);
        using var body = JsonDocument.Parse(await second.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("data").GetProperty("added").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task Everyone_else_gets_403_and_anonymous_callers_401()
    {
        await _factory.SeedAsync(_ => 0);
        var college = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });
        var tokens = new[]
        {
            TestTokens.Staff(RoleConstants.ProgramAdministrator), TestTokens.Staff(RoleConstants.OperationsAnalyst),
            TestTokens.Staff(RoleConstants.ReadOnly), college, TestTokens.Student(), TestTokens.Preview(Guid.NewGuid()),
        };

        foreach (var token in tokens)
        {
            (await Send(token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        (await Send(token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private async Task<HttpResponseMessage> Send(string? token)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, Seed);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.SendAsync(request);
    }
}
