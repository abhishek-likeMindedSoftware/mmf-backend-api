using System.Net;
using System.Net.Http.Headers;
using System.Text;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Content;

/// <summary>Who may use the content endpoints (DHE_CONSOLE_PLAN.md sections 7.3 and 8.3): DHE staff read and preview, Program Administrators change.</summary>
public sealed class ContentEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Update = "{\"body\":\"Hello {{preferred_name}}\",\"title\":\"T\",\"page\":\"claim\"}";
    private const string Create = "{\"code\":\"endpoint_test_ack\",\"body\":\"I agree.\",\"isRequired\":true}";
    private const string CreateEmail = "{\"code\":\"new_offer\",\"language\":\"es\",\"subject\":\"Nueva oferta\",\"body\":\"<p>Hola</p>\"}";
    private const string CreateEmailCustom = "{\"code\":\"fafsa_reminder\",\"language\":\"en\",\"subject\":\"Reminder\",\"body\":\"<p>Hi</p>\"}";
    private const string Translate ="{\"language\":\"es\"}";
    private const string Preview = "{\"type\":\"blocks\",\"body\":\"Hello\",\"language\":\"en\"}";

    private static readonly string[] Types = ["blocks", "acknowledgments", "consents", "email-templates"];

    private readonly AuthApiFactory _factory;

    public ContentEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Staff_read_every_type_and_other_callers_get_403()
    {
        await _factory.SeedAsync(_ => 0);
        var college = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });

        foreach (var type in Types)
        {
            var url = $"/api/console/content/{type}";
            (await Send(HttpMethod.Get, url, TestTokens.Staff(RoleConstants.ReadOnly))).StatusCode.Should().Be(HttpStatusCode.OK, url);
            (await Send(HttpMethod.Get, $"{url}/values?field=status", TestTokens.Staff())).StatusCode.Should().Be(HttpStatusCode.OK, url);
            (await Send(HttpMethod.Get, $"{url}/{Guid.NewGuid()}", TestTokens.Staff())).StatusCode.Should().Be(HttpStatusCode.NotFound, url);
            (await Send(HttpMethod.Get, url, college)).StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
            (await Send(HttpMethod.Get, url, TestTokens.Student())).StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
            (await Send(HttpMethod.Get, url, token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, url);
        }

        (await Send(HttpMethod.Get, "/api/console/content/letters", TestTokens.Staff())).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Post, "/api/console/content/preview", college, Preview)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData(RoleConstants.OperationsAnalyst)]
    [InlineData(RoleConstants.ReadOnly)]
    public async Task Analysts_and_readers_cannot_change_content(string role)
    {
        await _factory.SeedAsync(_ => 0);
        var token = TestTokens.Staff(role);
        var url = $"/api/console/content/blocks/{Guid.NewGuid()}";

        (await Send(HttpMethod.Put, url, token, Update)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Post, $"{url}/new-version", token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Post, $"{url}/publish", token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Post, $"{url}/translate", token, Translate)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Post, $"{url}/retire", token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Post, "/api/console/content/acknowledgments", token, Create)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Post, "/api/console/content/email-templates", token, CreateEmail)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Staff_read_the_email_codes_and_other_callers_get_403()
    {
        await _factory.SeedAsync(_ => 0);
        const string url = "/api/console/content/email-templates/codes";

        (await Send(HttpMethod.Get, url, TestTokens.Staff(RoleConstants.ReadOnly))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, url, TestTokens.Student())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Get, url, token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Send(HttpMethod.Get, "/api/console/content/acknowledgments/codes", TestTokens.Staff())).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(RoleConstants.ProgramAdministrator)]
    [InlineData(RoleConstants.SuperAdministrator)]
    public async Task Administrators_reach_the_content_rules(string role)
    {
        await _factory.SeedAsync(_ => 0);
        var token = TestTokens.Staff(role);
        var url = $"/api/console/content/blocks/{Guid.NewGuid()}";

        // Past authorization, an unknown version is 404.
        (await Send(HttpMethod.Put, url, token, Update)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Post, $"{url}/new-version", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Post, $"{url}/publish", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Post, $"{url}/translate", token, Translate)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Post, $"{url}/retire", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // A new acknowledgment is created as a draft; the same code twice is a conflict.
        var create = $"{{\"code\":\"t{Guid.NewGuid().ToString("N")[..20]}\",\"body\":\"I agree.\",\"isRequired\":true}}";
        (await Send(HttpMethod.Post, "/api/console/content/acknowledgments", token, create)).StatusCode.Should().Be(HttpStatusCode.Created);
        (await Send(HttpMethod.Post, "/api/console/content/acknowledgments", token, create)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Past authorization, an email template with a code the system does not send is refused (nothing is saved).
        (await Send(HttpMethod.Post, "/api/console/content/email-templates", token, CreateEmailCustom)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Staff_reach_the_preview_rules()
    {
        await _factory.SeedAsync(_ => 0);

        // An unknown merge field gets past authorization and stops at the rules.
        const string unknown = "{\"type\":\"blocks\",\"body\":\"Hello {{nickname}}\",\"language\":\"en\"}";
        (await Send(HttpMethod.Post, "/api/console/content/preview", TestTokens.Staff(RoleConstants.ReadOnly), unknown))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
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
