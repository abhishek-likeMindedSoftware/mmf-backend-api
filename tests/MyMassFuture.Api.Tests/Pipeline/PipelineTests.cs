using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Pipeline;

/// <summary>The envelope, status codes, auth, errors and headers, end to end through the real pipeline.</summary>
public class PipelineTests : IClassFixture<ProbeApiFactory>
{
    private readonly ProbeApiFactory _factory;

    public PipelineTests(ProbeApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Health_is_anonymous_and_healthy()
    {
        var response = await _factory.CreateClient().GetAsync("/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("Healthy");
    }

    [Fact]
    public async Task Responses_carry_a_correlation_id_and_security_headers()
    {
        var response = await _factory.CreateClient().GetAsync("/health");

        response.Headers.GetValues("X-Correlation-Id").Single().Should().NotBeNullOrWhiteSpace();
        response.Headers.GetValues("X-Content-Type-Options").Single().Should().Be("nosniff");
        response.Headers.GetValues("X-Frame-Options").Single().Should().Be("DENY");
        response.Headers.GetValues("Content-Security-Policy").Single().Should().Contain("default-src 'none'");
    }

    [Fact]
    public async Task A_safe_incoming_correlation_id_is_kept()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Correlation-Id", "demo-run-0001");

        var response = await client.GetAsync("/health");

        response.Headers.GetValues("X-Correlation-Id").Single().Should().Be("demo-run-0001");
    }

    [Fact]
    public async Task An_unsafe_incoming_correlation_id_is_replaced()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation("X-Correlation-Id", "bad id; with spaces");

        var response = await client.GetAsync("/health");

        response.Headers.GetValues("X-Correlation-Id").Single().Should().NotBe("bad id; with spaces");
    }

    [Fact]
    public async Task Unknown_route_returns_404_envelope_to_a_signed_in_caller()
    {
        var response = await Client(TestTokens.Staff()).GetAsync("/api/does-not-exist");

        var body = await Envelope(response, HttpStatusCode.NotFound);
        body.GetProperty("errorCode").GetString().Should().Be(ErrorCodes.NotFound);
    }

    [Fact]
    public async Task Unknown_route_returns_401_to_an_anonymous_caller()
    {
        // The fallback policy also covers unmatched routes, so anonymous callers cannot map the API.
        var response = await _factory.CreateClient().GetAsync("/api/does-not-exist");

        await Envelope(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task No_token_returns_401_envelope()
    {
        var response = await _factory.CreateClient().GetAsync("/api/test-probe/staff");

        var body = await Envelope(response, HttpStatusCode.Unauthorized);
        body.GetProperty("statusText").GetString().Should().Be("Unauthorized");
    }

    [Fact]
    public async Task Expired_token_returns_401()
    {
        var token = TestTokens.Create(AppNames.Console, [RoleConstants.OperationsAnalyst], lifetime: TimeSpan.FromMinutes(-10));

        var response = await Client(token).GetAsync("/api/test-probe/staff");

        await Envelope(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Token_signed_with_another_key_returns_401()
    {
        var token = TestTokens.Staff();
        var tampered = token[..^4] + (token.EndsWith("AAAA", StringComparison.Ordinal) ? "BBBB" : "AAAA");

        var response = await Client(tampered).GetAsync("/api/test-probe/staff");

        await Envelope(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Wrong_role_returns_403_envelope()
    {
        var response = await Client(TestTokens.Student()).GetAsync("/api/test-probe/staff");

        var body = await Envelope(response, HttpStatusCode.Forbidden);
        body.GetProperty("errorCode").GetString().Should().Be(ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task Staff_role_on_a_portal_token_returns_403()
    {
        var token = TestTokens.Create(AppNames.Portal, [RoleConstants.OperationsAnalyst]);

        var response = await Client(token).GetAsync("/api/test-probe/staff");

        await Envelope(response, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Right_role_returns_200_envelope_with_data()
    {
        var response = await Client(TestTokens.Staff()).GetAsync("/api/test-probe/staff");

        var body = await Envelope(response, HttpStatusCode.OK);
        body.GetProperty("data").GetString().Should().Be("hello");
        body.TryGetProperty("errorCode", out _).Should().BeFalse("errorCode is omitted when null");
    }

    [Fact]
    public async Task Institution_policy_needs_the_institution_claim()
    {
        var withoutClaim = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser]);
        var withClaim = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });

        (await Client(withoutClaim).GetAsync("/api/test-probe/institution")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client(withClaim).GetAsync("/api/test-probe/institution")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Unexpected_error_returns_500_envelope_without_internals()
    {
        var response = await _factory.CreateClient().GetAsync("/api/test-probe/throw");

        var raw = await response.Content.ReadAsStringAsync();
        raw.Should().NotContain("hunter2").And.NotContain("InvalidOperationException");
        await Envelope(response, HttpStatusCode.InternalServerError);
    }

    [Fact]
    public async Task Invalid_body_returns_400_VALIDATION_FAILED_with_field_errors()
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/test-probe/validate", new { email = "not-an-email" });

        var body = await Envelope(response, HttpStatusCode.BadRequest);
        body.GetProperty("errorCode").GetString().Should().Be(ErrorCodes.ValidationFailed);
        body.GetProperty("data").GetProperty("errors").GetProperty("email")[0].GetString().Should().Be("Enter a valid email address.");
    }

    [Fact]
    public async Task Service_validation_failure_returns_field_errors()
    {
        var response = await _factory.CreateClient().GetAsync("/api/test-probe/validation-result");

        var body = await Envelope(response, HttpStatusCode.BadRequest);
        body.GetProperty("data").GetProperty("errors").GetProperty("mobilePhone").GetArrayLength().Should().Be(1);
    }

    [Theory]
    [InlineData("Ok", HttpStatusCode.OK, null)]
    [InlineData("Invalid", HttpStatusCode.BadRequest, "CLAIM_WINDOW_CLOSED")]
    [InlineData("Unauthorized", HttpStatusCode.Unauthorized, "AUTH_SESSION_ENDED")]
    [InlineData("NotFound", HttpStatusCode.NotFound, "NOT_FOUND")]
    [InlineData("Forbidden", HttpStatusCode.Forbidden, "FORBIDDEN")]
    [InlineData("Conflict", HttpStatusCode.Conflict, "CLAIM_ACTIVE_EXISTS")]
    public async Task Service_result_kinds_map_to_status_codes(string kind, HttpStatusCode expected, string? errorCode)
    {
        var response = await _factory.CreateClient().GetAsync($"/api/test-probe/result/{kind}");

        var body = await Envelope(response, expected);
        if (errorCode is null)
        {
            body.TryGetProperty("errorCode", out _).Should().BeFalse();
        }
        else
        {
            body.GetProperty("errorCode").GetString().Should().Be(errorCode);
        }
    }

    [Fact]
    public async Task Success_status_can_be_201()
    {
        var response = await _factory.CreateClient().GetAsync("/api/test-probe/created");

        await Envelope(response, HttpStatusCode.Created);
    }

    [Fact]
    public async Task Swagger_document_is_served_in_development()
    {
        var response = await _factory.CreateClient().GetAsync("/swagger/v1/swagger.json");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Contain("\"Bearer\"");
    }

    private HttpClient Client(string token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>Asserts the status and the envelope shape, and returns the parsed body.</summary>
    private static async Task<JsonElement> Envelope(HttpResponseMessage response, HttpStatusCode expected)
    {
        response.StatusCode.Should().Be(expected);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/json");

        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        body.GetProperty("status").GetInt32().Should().Be((int)expected);
        body.GetProperty("statusText").GetString().Should().Be(expected.ToString());
        body.GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
        body.GetProperty("timestamp").GetDateTime().Kind.Should().Be(DateTimeKind.Utc);
        body.TryGetProperty("data", out _).Should().BeTrue();
        return body;
    }
}
