using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Grid;

/// <summary>
/// <c>GET /api/console/roles</c> (DHE_CONSOLE_PLAN.md section 8.3): Program and Super Administrators; other roles 403,
/// anonymous 401.
/// </summary>
public sealed class RoleEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Roles = "/api/console/roles";

    private readonly AuthApiFactory _factory;

    public RoleEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData(RoleConstants.ProgramAdministrator)]
    [InlineData(RoleConstants.SuperAdministrator)]
    public async Task Administrators_get_the_roles_with_string_audiences(string role)
    {
        await _factory.SeedAsync(_ => 0);

        var response = await Get(TestTokens.Staff(role));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var roles = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("data");
        roles.GetArrayLength().Should().Be(5);
        roles[0].GetProperty("key").GetString().Should().Be(RoleConstants.SuperAdministrator);
        roles[0].GetProperty("isLocked").GetBoolean().Should().BeTrue();
        roles[4].GetProperty("audience").GetString().Should().Be("Institution");
    }

    [Theory]
    [InlineData(RoleConstants.OperationsAnalyst)]
    [InlineData(RoleConstants.ReadOnly)]
    [InlineData(RoleConstants.Student)]
    public async Task Other_roles_get_403(string role) =>
        (await Get(TestTokens.Staff(role))).StatusCode.Should().Be(HttpStatusCode.Forbidden);

    [Fact]
    public async Task Anonymous_callers_get_401() =>
        (await Get(token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

    private async Task<HttpResponseMessage> Get(string? token)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, Roles);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.SendAsync(request);
    }
}
