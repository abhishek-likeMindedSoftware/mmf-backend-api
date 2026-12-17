using System.Net;
using System.Net.Http.Headers;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Operations;

/// <summary>
/// Who may open <c>GET /api/console/attention</c>: every console role; institution users only with a college on the token.
/// Students, guardians and anonymous callers are turned away.
/// </summary>
public sealed class AttentionEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Attention = "/api/console/attention";

    private readonly AuthApiFactory _factory;

    public AttentionEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    public static TheoryData<string> StaffRoles =>
        [RoleConstants.SuperAdministrator, RoleConstants.ProgramAdministrator, RoleConstants.OperationsAnalyst, RoleConstants.ReadOnly];

    [Theory]
    [MemberData(nameof(StaffRoles))]
    public async Task Every_staff_role_opens_it(string role) =>
        (await Send(TestTokens.Staff(role))).StatusCode.Should().Be(HttpStatusCode.OK);

    [Fact]
    public async Task An_institution_user_needs_a_college_on_the_token()
    {
        var college = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });

        (await Send(college)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser]))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Students_and_guardians_get_403_and_anonymous_callers_401()
    {
        (await Send(TestTokens.Student())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(TestTokens.Create(AppNames.Portal, [RoleConstants.Guardian]))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private async Task<HttpResponseMessage> Send(string? token)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, Attention);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.SendAsync(request);
    }
}
