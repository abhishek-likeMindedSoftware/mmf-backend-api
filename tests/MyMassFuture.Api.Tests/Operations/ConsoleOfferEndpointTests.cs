using System.Net;
using System.Net.Http.Headers;
using System.Text;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Operations;

/// <summary>Who may use the console Offers endpoints: DHE staff read, Program Administrators withdraw (DHE_CONSOLE_PLAN.md section 8.3).</summary>
public sealed class ConsoleOfferEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Offers = "/api/console/offers";
    private const string Reason = "{\"reason\":\"The college closed this program for the term.\"}";

    private readonly AuthApiFactory _factory;

    public ConsoleOfferEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    public static TheoryData<string> Staff =>
        [RoleConstants.SuperAdministrator, RoleConstants.ProgramAdministrator, RoleConstants.OperationsAnalyst, RoleConstants.ReadOnly];

    [Theory]
    [MemberData(nameof(Staff))]
    public async Task DHE_staff_read_offers_and_an_unknown_offer_is_404(string role)
    {
        await _factory.SeedAsync(_ => 0);
        var token = TestTokens.Staff(role);

        (await Send(HttpMethod.Get, Offers, token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, $"{Offers}/values?field=status", token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, $"{Offers}/{Guid.NewGuid()}", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Withdraw_is_for_Program_Administrators()
    {
        await _factory.SeedAsync(_ => 0);
        var url = $"{Offers}/{Guid.NewGuid()}/withdraw";

        (await Send(HttpMethod.Post, url, TestTokens.Staff(RoleConstants.ProgramAdministrator), Reason)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Post, url, TestTokens.Staff(RoleConstants.SuperAdministrator), Reason)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Post, url, TestTokens.Staff(RoleConstants.OperationsAnalyst), Reason)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Post, url, TestTokens.Staff(RoleConstants.ReadOnly), Reason)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task College_and_student_callers_get_403_and_anonymous_callers_401()
    {
        var college = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });
        var id = Guid.NewGuid();
        var calls = new (HttpMethod Method, string Url)[]
        {
            (HttpMethod.Get, Offers), (HttpMethod.Get, $"{Offers}/values?field=status"), (HttpMethod.Get, $"{Offers}/export"),
            (HttpMethod.Get, $"{Offers}/{id}"), (HttpMethod.Post, $"{Offers}/{id}/withdraw"),
        };

        foreach (var (method, url) in calls)
        {
            foreach (var token in new[] { college, TestTokens.Student() })
            {
                (await Send(method, url, token, Reason)).StatusCode.Should().Be(HttpStatusCode.Forbidden, $"{method} {url}");
            }

            (await Send(method, url, token: null, Reason)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, $"{method} {url}");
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
