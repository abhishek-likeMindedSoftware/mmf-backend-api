using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Grid;

/// <summary>
/// Adding, editing and resetting console users (DHE_CONSOLE_PLAN.md section 8.3): Program and Super Administrators only;
/// other roles 403, anonymous 401, a portal account or unknown id 404.
/// </summary>
public sealed class UserEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Users = "/api/console/users";
    private const string Reason = "Adding a new analyst for the spring term";

    private readonly AuthApiFactory _factory;

    public UserEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task An_administrator_adds_a_user_reads_it_edits_it_and_resets_the_password()
    {
        await _factory.SeedAsync(_ => 0);
        var token = TestTokens.Staff(RoleConstants.ProgramAdministrator);

        var created = await Send(HttpMethod.Post, Users, token, NewUser("api.analyst"));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var user = (await Body(created)).GetProperty("data");
        user.GetProperty("userName").GetString().Should().Be("api.analyst");
        user.GetProperty("firstName").GetString().Should().Be("Api");
        user.GetProperty("mustChangePassword").GetBoolean().Should().BeTrue();
        var id = user.GetProperty("id").GetString();

        (await Send(HttpMethod.Get, $"{Users}/{id}", token)).StatusCode.Should().Be(HttpStatusCode.OK);

        var updated = await Send(HttpMethod.Put, $"{Users}/{id}", token, new
        {
            firstName = "Api",
            lastName = "Reader",
            phoneNumber = (string?)null,
            roles = new[] { RoleConstants.ReadOnly },
            institutionCode = (string?)null,
            isActive = true,
            reason = Reason,
        });
        updated.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Body(updated)).GetProperty("data").GetProperty("displayName").GetString().Should().Be("Api Reader");

        var reset = await Send(HttpMethod.Post, $"{Users}/{id}/reset-password", token, new { reason = Reason });
        reset.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Body(reset)).GetProperty("data").GetProperty("temporaryPassword").GetString().Should().StartWith("Temp-");
    }

    [Fact]
    public async Task A_taken_username_is_a_409_and_a_bad_one_a_400()
    {
        await _factory.SeedAsync(_ => 0);
        var token = TestTokens.Staff(RoleConstants.SuperAdministrator);
        (await Send(HttpMethod.Post, Users, token, NewUser("taken.name"))).StatusCode.Should().Be(HttpStatusCode.Created);

        var taken = await Send(HttpMethod.Post, Users, token, NewUser("Taken.Name", email: "other.person@example.org"));
        taken.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Body(taken)).GetProperty("errorCode").GetString().Should().Be(UserErrorCodes.UserNameTaken);

        (await Send(HttpMethod.Post, Users, token, NewUser("bad@name", email: "bad.name@example.org"))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(RoleConstants.OperationsAnalyst)]
    [InlineData(RoleConstants.ReadOnly)]
    public async Task Other_staff_get_403_and_anonymous_callers_401(string role)
    {
        var id = Guid.NewGuid();
        foreach (var (method, url, body) in Calls(id))
        {
            (await Send(method, url, TestTokens.Staff(role), body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await Send(method, url, token: null, body)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
    }

    [Fact]
    public async Task A_portal_account_is_not_found()
    {
        var student = await _factory.SeedAsync(s => s.AddUser("users.endpoint.student@example.org", RoleConstants.Student));

        foreach (var (method, url, body) in Calls(student.Id).Where(c => c.Method != HttpMethod.Post || c.Url.EndsWith("reset-password", StringComparison.Ordinal)))
        {
            (await Send(method, url, TestTokens.Staff(RoleConstants.SuperAdministrator), body)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
    }

    private static IEnumerable<(HttpMethod Method, string Url, object? Body)> Calls(Guid id) =>
    [
        (HttpMethod.Get, $"{Users}/{id}", null),
        (HttpMethod.Post, Users, NewUser("refused.user")),
        (HttpMethod.Put, $"{Users}/{id}", new { firstName = "A", lastName = "B", roles = new[] { RoleConstants.ReadOnly }, isActive = true, reason = Reason }),
        (HttpMethod.Post, $"{Users}/{id}/reset-password", new { reason = Reason }),
    ];

    private static object NewUser(string userName, string? email = null) => new
    {
        firstName = "Api",
        lastName = "Analyst",
        userName,
        email = email ?? $"{userName}@example.org",
        phoneNumber = "617-555-0100",
        password = "Chosen-pass-2027",
        mustChangePassword = true,
        roles = new[] { RoleConstants.OperationsAnalyst },
        institutionCode = (string?)null,
        reason = Reason,
    };

    private async Task<HttpResponseMessage> Send(HttpMethod method, string url, string? token, object? body = null)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.SendAsync(request);
    }

    private static async Task<JsonElement> Body(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
}
