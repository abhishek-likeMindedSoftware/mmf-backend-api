using System.Net;
using System.Net.Http.Headers;
using System.Text;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Operations;

/// <summary>
/// Who may use the Student 360 claim actions (DHE_CONSOLE_PLAN.md section 8.3): withdraw on behalf is Program Administrator only,
/// resend confirmation and Impersonate need a staff operator, and View as student is open to every staff role. Unknown records are 404.
/// </summary>
public sealed class StudentActionEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Students = "/api/console/students";
    private const string Claims = "/api/console/claims";
    private const string UnknownClaim = "DA-0000-000000";
    private const string Reason = "{\"reason\":\"The student asked DHE by phone.\"}";
    private const string Withdraw = "{\"reasonCode\":\"Other\",\"reason\":\"The student asked DHE by phone.\"}";

    private readonly AuthApiFactory _factory;

    public StudentActionEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    public static TheoryData<string> AllStaff =>
        [RoleConstants.SuperAdministrator, RoleConstants.ProgramAdministrator, RoleConstants.OperationsAnalyst, RoleConstants.ReadOnly];

    [Theory]
    [MemberData(nameof(AllStaff))]
    public async Task Every_staff_role_may_ask_for_a_preview_token(string role)
    {
        await _factory.SeedAsync(_ => 0);

        (await Send($"{Students}/{Guid.NewGuid()}/preview-token", TestTokens.Staff(role))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Staff_operators_impersonate_and_read_only_staff_get_403()
    {
        await _factory.SeedAsync(_ => 0);
        var url = $"{Students}/{Guid.NewGuid()}/impersonation";

        (await Send(url, TestTokens.Staff(RoleConstants.SuperAdministrator))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(url, TestTokens.Staff(RoleConstants.ProgramAdministrator))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(url, TestTokens.Staff(RoleConstants.OperationsAnalyst))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(url, TestTokens.Staff(RoleConstants.ReadOnly))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_portal_redeem_is_anonymous_and_refuses_an_unknown_code()
    {
        await _factory.SeedAsync(_ => 0);

        var response = await Send("/api/auth/portal/impersonation", token: null, "{\"code\":\"not-a-real-code\"}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain(AuthErrorCodes.TokenInvalid);
    }

    [Fact]
    public async Task An_impersonation_token_cannot_change_the_password_or_reach_the_console()
    {
        await _factory.SeedAsync(_ => 0);
        var token = TestTokens.Impersonation();

        var password = await Send("/api/auth/change-password", token, "{\"currentPassword\":\"Whatever-1\",\"newPassword\":\"Another-pass-2\"}");
        password.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await password.Content.ReadAsStringAsync()).Should().Contain(ErrorCodes.ImpersonationNotAllowed);
        (await Send($"{Students}/{Guid.NewGuid()}/impersonation", token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Staff_operators_resend_and_read_only_staff_get_403()
    {
        await _factory.SeedAsync(_ => 0);
        var url = $"{Students}/{Guid.NewGuid()}/resend-confirmation";

        (await Send(url, TestTokens.Staff(RoleConstants.OperationsAnalyst), Reason)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(url, TestTokens.Staff(RoleConstants.ProgramAdministrator), Reason)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(url, TestTokens.Staff(RoleConstants.ReadOnly), Reason)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Only_program_administrators_withdraw_on_behalf()
    {
        await _factory.SeedAsync(_ => 0);
        var url = $"{Claims}/{UnknownClaim}/withdraw";

        (await Send(url, TestTokens.Staff(RoleConstants.ProgramAdministrator), Withdraw)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(url, TestTokens.Staff(RoleConstants.SuperAdministrator), Withdraw)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(url, TestTokens.Staff(RoleConstants.OperationsAnalyst), Withdraw)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(url, TestTokens.Staff(RoleConstants.ReadOnly), Withdraw)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task College_users_students_and_preview_tokens_get_403_and_anonymous_callers_401()
    {
        var college = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });
        var id = Guid.NewGuid();
        var calls = new (string Url, string Body)[]
        {
            ($"{Students}/{id}/preview-token", "{}"), ($"{Students}/{id}/resend-confirmation", Reason), ($"{Claims}/{UnknownClaim}/withdraw", Withdraw),
            ($"{Students}/{id}/impersonation", "{}"),
        };

        foreach (var (url, body) in calls)
        {
            foreach (var token in new[] { college, TestTokens.Student(), TestTokens.Preview(id) })
            {
                (await Send(url, token, body)).StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
            }

            (await Send(url, token: null, body)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, url);
        }
    }

    private async Task<HttpResponseMessage> Send(string url, string? token, string json = "{}")
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.SendAsync(request);
    }
}
