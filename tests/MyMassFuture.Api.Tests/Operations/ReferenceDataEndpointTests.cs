using System.Net;
using System.Net.Http.Headers;
using System.Text;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Operations;

/// <summary>Who may use the Reference Data endpoints: DHE staff read, Program Administrators add and change.</summary>
public sealed class ReferenceDataEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Body = "{\"item\":{\"deseOrgCode\":\"X1\",\"name\":\"N\",\"district\":\"D\",\"city\":\"C\"},\"reason\":\"short\"}";

    private static readonly string[] Sets = ["institutions", "programs", "terms", "high-schools", "interest-areas", "lookup-categories", "lookups", "channels"];

    private static readonly string[] RuleSets = ["field-policies", "identity-questions", "task-templates"];

    private readonly AuthApiFactory _factory;

    public ReferenceDataEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Staff_read_every_set_and_other_callers_get_403()
    {
        await _factory.SeedAsync(_ => 0);
        var college = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });

        foreach (var set in Sets)
        {
            var url = $"/api/console/reference/{set}";
            (await Send(HttpMethod.Get, url, TestTokens.Staff(RoleConstants.ReadOnly))).StatusCode.Should().Be(HttpStatusCode.OK, url);
            (await Send(HttpMethod.Get, $"{url}/{Guid.NewGuid()}", TestTokens.Staff())).StatusCode.Should().Be(HttpStatusCode.NotFound, url);
            (await Send(HttpMethod.Get, url, college)).StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
            (await Send(HttpMethod.Get, url, TestTokens.Student())).StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
            (await Send(HttpMethod.Get, url, token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, url);
            (await Send(HttpMethod.Post, url, TestTokens.Staff(RoleConstants.OperationsAnalyst), Body)).StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
            (await Send(HttpMethod.Put, $"{url}/{Guid.NewGuid()}", TestTokens.Staff(RoleConstants.ReadOnly), Body))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
        }
    }

    [Fact]
    public async Task Only_Program_Administrators_use_the_rules_sets()
    {
        await _factory.SeedAsync(_ => 0);
        var college = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });

        foreach (var set in RuleSets)
        {
            var url = $"/api/console/reference/{set}";
            (await Send(HttpMethod.Get, url, TestTokens.Staff(RoleConstants.ProgramAdministrator))).StatusCode.Should().Be(HttpStatusCode.OK, url);
            (await Send(HttpMethod.Get, url, TestTokens.Staff(RoleConstants.SuperAdministrator))).StatusCode.Should().Be(HttpStatusCode.OK, url);
            (await Send(HttpMethod.Get, $"{url}/{Guid.NewGuid()}", TestTokens.Staff(RoleConstants.ProgramAdministrator)))
                .StatusCode.Should().Be(HttpStatusCode.NotFound, url);
            (await Send(HttpMethod.Get, url, TestTokens.Staff(RoleConstants.OperationsAnalyst))).StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
            (await Send(HttpMethod.Get, $"{url}/values?field=isActive", TestTokens.Staff(RoleConstants.ReadOnly)))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
            (await Send(HttpMethod.Get, $"{url}/export", TestTokens.Staff(RoleConstants.ReadOnly))).StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
            (await Send(HttpMethod.Get, url, college)).StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
            (await Send(HttpMethod.Get, url, TestTokens.Student())).StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
            (await Send(HttpMethod.Get, url, token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, url);
            (await Send(HttpMethod.Post, url, TestTokens.Staff(RoleConstants.OperationsAnalyst), Body)).StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
            (await Send(HttpMethod.Put, $"{url}/{Guid.NewGuid()}", TestTokens.Staff(RoleConstants.ReadOnly), Body))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
        }

        // A short reason gets past authorization and stops at the rules.
        const string question = "{\"item\":{\"code\":\"X1\",\"prompt\":\"P\",\"sourceField\":\"City\",\"distractorRule\":\"NearbyCities\",\"choiceCount\":4},\"reason\":\"short\"}";
        (await Send(HttpMethod.Post, "/api/console/reference/identity-questions", TestTokens.Staff(RoleConstants.ProgramAdministrator), question))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Program_Administrators_reach_the_save_rules()
    {
        await _factory.SeedAsync(_ => 0);

        // A short reason gets past authorization and stops at the rules.
        (await Send(HttpMethod.Post, "/api/console/reference/high-schools", TestTokens.Staff(RoleConstants.ProgramAdministrator), Body))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        const string category = "{\"item\":{\"code\":\"FavoriteColor\",\"name\":\"Favorite colors\"},\"reason\":\"short\"}";
        (await Send(HttpMethod.Post, "/api/console/reference/lookup-categories", TestTokens.Staff(RoleConstants.ProgramAdministrator), category))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Send(HttpMethod.Post, "/api/console/reference/lookup-categories", TestTokens.Staff(RoleConstants.OperationsAnalyst), category))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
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
