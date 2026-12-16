using System.Net;
using System.Net.Http.Headers;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Operations;

/// <summary>
/// Who may read Security &gt; Audit Log (DHE_CONSOLE_PLAN.md section 8.3): Program and Super Administrators and Read-only staff.
/// Operations Analysts, college users, students and preview tokens get 403; anonymous callers 401.
/// </summary>
public sealed class AuditEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Audit = "/api/console/audit";

    private readonly AuthApiFactory _factory;

    public AuditEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    public static TheoryData<string> Readers => [RoleConstants.SuperAdministrator, RoleConstants.ProgramAdministrator, RoleConstants.ReadOnly];

    [Theory]
    [MemberData(nameof(Readers))]
    public async Task Administrators_and_read_only_staff_read_the_audit_log(string role)
    {
        await _factory.SeedAsync(_ => 0);
        var token = TestTokens.Staff(role);

        (await Get(Audit, token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Get($"{Audit}/values?field=action", token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Get($"{Audit}/export?format=csv", token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Get($"{Audit}?sort=oldValue", token)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Other_roles_get_403_and_anonymous_callers_401()
    {
        var college = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });
        var tokens = new[] { TestTokens.Staff(RoleConstants.OperationsAnalyst), college, TestTokens.Student(), TestTokens.Preview(Guid.NewGuid()) };

        foreach (var url in new[] { Audit, $"{Audit}/values?field=action", $"{Audit}/export" })
        {
            foreach (var token in tokens)
            {
                (await Get(url, token)).StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
            }

            (await Get(url, token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, url);
        }
    }

    private async Task<HttpResponseMessage> Get(string url, string? token)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.SendAsync(request);
    }
}
