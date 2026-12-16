using System.Net;
using System.Net.Http.Headers;
using System.Text;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Operations;

/// <summary>Who may use the Profile corrections endpoints: Program Administrators and Operations Analysts (DHE_CONSOLE_PLAN.md section 8.3).</summary>
public sealed class CorrectionEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Corrections = "/api/console/corrections";
    private const string Note = "{\"resolutionNote\":\"Checked against the student's documents.\"}";

    private readonly AuthApiFactory _factory;

    public CorrectionEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    public static TheoryData<string> Operators => [RoleConstants.SuperAdministrator, RoleConstants.ProgramAdministrator, RoleConstants.OperationsAnalyst];

    [Theory]
    [MemberData(nameof(Operators))]
    public async Task Staff_operators_open_the_grid_and_an_unknown_request_is_404(string role)
    {
        await _factory.SeedAsync(_ => 0);
        var token = TestTokens.Staff(role);

        (await Send(HttpMethod.Get, Corrections, token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, $"{Corrections}/values?field=status", token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Post, $"{Corrections}/{Guid.NewGuid()}/approve", token, Note)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Post, $"{Corrections}/{Guid.NewGuid()}/reject", token, Note)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Read_only_institution_and_student_callers_get_403_and_anonymous_callers_401()
    {
        var college = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });
        var id = Guid.NewGuid();
        var calls = new (HttpMethod Method, string Url)[]
        {
            (HttpMethod.Get, Corrections), (HttpMethod.Get, $"{Corrections}/values?field=status"), (HttpMethod.Get, $"{Corrections}/export"),
            (HttpMethod.Post, $"{Corrections}/{id}/approve"), (HttpMethod.Post, $"{Corrections}/{id}/reject"),
        };

        foreach (var (method, url) in calls)
        {
            foreach (var token in new[] { TestTokens.Staff(RoleConstants.ReadOnly), college, TestTokens.Student() })
            {
                (await Send(method, url, token, Note)).StatusCode.Should().Be(HttpStatusCode.Forbidden, $"{method} {url}");
            }

            (await Send(method, url, token: null, Note)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, $"{method} {url}");
        }
    }

    private async Task<HttpResponseMessage> Send(HttpMethod method, string url, string? token, string? json = null)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(method, url);
        if (json is not null && method != HttpMethod.Get)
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
