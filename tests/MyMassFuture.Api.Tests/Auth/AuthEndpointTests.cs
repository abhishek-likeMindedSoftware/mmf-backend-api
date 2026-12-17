using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;
using MyMassFuture.Api.Auth;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.Enums;
using MyMassFuture.TestSupport;

namespace MyMassFuture.Api.Tests.Auth;

/// <summary>
/// The auth endpoints end to end (MASTER_PLAN.md section 5.5): cookies, refresh, logout, policies by app, the preview
/// guard, the LinkedStudent policy and persona sign-in.
/// </summary>
public sealed class AuthEndpointTests : IClassFixture<AuthApiFactory>
{
    private readonly AuthApiFactory _factory;

    public AuthEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Portal_login_sets_a_strict_http_only_refresh_cookie_and_the_token_opens_me()
    {
        await _factory.SeedAsync(s => s.AddUser("login.student@example.org", RoleConstants.Student));
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/portal/login", new { userNameOrEmail = "login.student@example.org", password = AccountSeeder.Password });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var cookie = RefreshCookie(response, RefreshCookies.PortalName)!;
        cookie.HttpOnly.Should().BeTrue();
        cookie.Secure.Should().BeTrue();
        cookie.SameSite.Should().Be(Microsoft.Net.Http.Headers.SameSiteMode.Strict);
        cookie.Path.ToString().Should().Be("/api/auth");

        var data = (await Body(response)).GetProperty("data");
        data.GetProperty("user").GetProperty("roles")[0].GetString().Should().Be(RoleConstants.Student);
        var me = await Send(client, HttpMethod.Get, "/api/auth/me", data.GetProperty("accessToken").GetString());
        me.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Body(me)).GetProperty("data").GetProperty("email").GetString().Should().Be("login.student@example.org");
    }

    [Fact]
    public async Task Refresh_without_a_body_rotates_the_portal_cookie()
    {
        await _factory.SeedAsync(s => s.AddUser("refresh.student@example.org", RoleConstants.Student));
        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/portal/login", new { userNameOrEmail = "refresh.student@example.org", password = AccountSeeder.Password });
        var first = RefreshCookie(login, RefreshCookies.PortalName)!.Value.ToString();

        var refresh = await SendWithCookie(client, "/api/auth/refresh", RefreshCookies.PortalName, first, body: null);

        refresh.StatusCode.Should().Be(HttpStatusCode.OK);
        RefreshCookie(refresh, RefreshCookies.PortalName)!.Value.ToString().Should().NotBe(first);
        (await Body(refresh)).GetProperty("data").GetProperty("accessToken").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Refresh_without_a_cookie_is_401_and_clears_the_cookie()
    {
        var response = await _factory.CreateClient().PostAsync("/api/auth/refresh", content: null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Body(response)).GetProperty("errorCode").GetString().Should().Be(AuthErrorCodes.SessionEnded);
        RefreshCookie(response, RefreshCookies.PortalName)!.Expires.Should().BeBefore(DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Console_refresh_reads_the_console_cookie_and_logout_ends_the_session()
    {
        await _factory.SeedAsync(s => s.AddUser("console.analyst@example.org", RoleConstants.OperationsAnalyst));
        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/console/login", new { userNameOrEmail = "console.analyst@example.org", password = AccountSeeder.Password });
        var cookie = RefreshCookie(login, RefreshCookies.ConsoleName)!.Value.ToString();

        var refresh = await SendWithCookie(client, "/api/auth/refresh", RefreshCookies.ConsoleName, cookie, new { app = "console" });
        refresh.StatusCode.Should().Be(HttpStatusCode.OK);
        var data = (await Body(refresh)).GetProperty("data");
        data.GetProperty("user").GetProperty("mustChangePassword").GetBoolean().Should().BeFalse();
        var rotated = RefreshCookie(refresh, RefreshCookies.ConsoleName)!.Value.ToString();

        using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout") { Content = JsonContent.Create(new { app = "console" }) };
        logout.Headers.Authorization = new AuthenticationHeaderValue("Bearer", data.GetProperty("accessToken").GetString());
        logout.Headers.Add("Cookie", $"{RefreshCookies.ConsoleName}={rotated}");
        var loggedOut = await client.SendAsync(logout);
        loggedOut.StatusCode.Should().Be(HttpStatusCode.OK);
        RefreshCookie(loggedOut, RefreshCookies.ConsoleName)!.Expires.Should().BeBefore(DateTimeOffset.UtcNow);

        (await SendWithCookie(client, "/api/auth/refresh", RefreshCookies.ConsoleName, rotated, new { app = "console" }))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Each_me_endpoint_refuses_the_other_apps_token_and_anonymous_callers()
    {
        var client = _factory.CreateClient();

        (await Send(client, HttpMethod.Get, "/api/auth/me", TestTokens.Staff())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(client, HttpMethod.Get, "/api/auth/console/me", TestTokens.Student())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(client, HttpMethod.Get, "/api/auth/me", token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Send(client, HttpMethod.Post, "/api/auth/change-password", token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Console_login_refuses_a_student_and_validates_the_body()
    {
        await _factory.SeedAsync(s => s.AddUser("wrong.app@example.org", RoleConstants.Student));
        var client = _factory.CreateClient();

        var student = await client.PostAsJsonAsync("/api/auth/console/login", new { userNameOrEmail = "wrong.app@example.org", password = AccountSeeder.Password });
        student.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Body(student)).GetProperty("errorCode").GetString().Should().Be(AuthErrorCodes.InvalidCredentials);

        var invalid = await client.PostAsJsonAsync("/api/auth/console/login", new { userNameOrEmail = "not-an-email", password = "" });
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Body(invalid)).GetProperty("errorCode").GetString().Should().Be(ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task Register_answers_201_and_sends_the_verification_email()
    {
        await _factory.SeedAsync(_ => 0);

        var response = await _factory.CreateClient().PostAsJsonAsync("/api/auth/portal/register", new { firstName = "Fresh", lastName = "Student", userName = "fresh.student", email = "fresh.student@example.org", password = "Fresh-password-9" });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        (await Body(response)).GetProperty("data").GetProperty("emailVerificationRequired").GetBoolean().Should().BeTrue();
        _factory.Email.Sent.Should().Contain(m => m.To == "fresh.student@example.org");
    }

    [Fact]
    public async Task Preview_token_may_read_me_but_nothing_else()
    {
        var record = await _factory.SeedAsync(s => s.AddStudent(null, LinkStatus.LinkedByVerification, sasid: "1055555555"));
        var client = _factory.CreateClient();
        var preview = TestTokens.Preview(record.Id);

        var me = await Send(client, HttpMethod.Get, "/api/auth/me", preview);
        me.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Body(me)).GetProperty("data").GetProperty("isPreview").GetBoolean().Should().BeTrue();

        foreach (var (method, path) in new[] { (HttpMethod.Post, "/api/auth/logout"), (HttpMethod.Post, "/api/auth/change-password"), (HttpMethod.Get, "/api/auth/console/me") })
        {
            var refused = await Send(client, method, path, preview);
            refused.StatusCode.Should().Be(HttpStatusCode.Forbidden, $"{method} {path}");
            (await Body(refused)).GetProperty("errorCode").GetString().Should().Be(ErrorCodes.PreviewReadOnly);
        }
    }

    [Fact]
    public async Task Linked_student_policy_needs_a_linked_record_owned_by_the_caller()
    {
        var (linkedUser, linked, lockedUser, locked) = await _factory.SeedAsync(s =>
        {
            var a = s.AddUser("linked.student@example.org", RoleConstants.Student);
            var b = s.AddUser("locked.student@example.org", RoleConstants.Student);
            return (a, s.AddStudent(a, LinkStatus.LinkedByVerification, sasid: "1066666666"), b, s.AddStudent(b, LinkStatus.Locked, sasid: "1077777777"));
        });
        var client = _factory.CreateClient();

        (await Send(client, HttpMethod.Get, "/api/test-probe/linked-student", TestTokens.Student(linkedUser.Id, linked.Id))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(client, HttpMethod.Get, "/api/test-probe/linked-student", TestTokens.Student(lockedUser.Id, locked.Id))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(client, HttpMethod.Get, "/api/test-probe/linked-student", TestTokens.Student(lockedUser.Id, linked.Id))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(client, HttpMethod.Get, "/api/test-probe/linked-student", TestTokens.Staff())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Demo_personas_and_persona_sign_in_work_in_development()
    {
        await _factory.SeedAsync(s => s.AddUser("erin.walsh@example.org", RoleConstants.ProgramAdministrator));
        var client = _factory.CreateClient();

        var portal = await client.GetAsync("/api/auth/demo/personas");
        (await Body(portal)).GetProperty("data").GetArrayLength().Should().Be(5);
        var console = await client.GetAsync("/api/auth/demo/personas?app=console");
        (await Body(console)).GetProperty("data").GetArrayLength().Should().Be(5);

        var erin = await client.PostAsync("/api/auth/demo/erin", content: null);
        erin.StatusCode.Should().Be(HttpStatusCode.OK);
        RefreshCookie(erin, RefreshCookies.ConsoleName).Should().NotBeNull();
        (await Body(erin)).GetProperty("data").GetProperty("user").GetProperty("roles")[0].GetString().Should().Be(RoleConstants.ProgramAdministrator);

        (await client.PostAsync("/api/auth/demo/nobody", content: null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path, string? token)
    {
        using var request = new HttpRequestMessage(method, path);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (method == HttpMethod.Post)
        {
            request.Content = JsonContent.Create(new { currentPassword = "x", newPassword = "y" });
        }

        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> SendWithCookie(HttpClient client, string path, string cookieName, string cookieValue, object? body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("Cookie", $"{cookieName}={cookieValue}");
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await client.SendAsync(request);
    }

    private static SetCookieHeaderValue? RefreshCookie(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? SetCookieHeaderValue.ParseList(values.ToList()).FirstOrDefault(c => c.Name == name)
            : null;

    private static async Task<JsonElement> Body(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
}

/// <summary>Persona sign-in does not exist when it is turned off (MASTER_PLAN.md section 5.2).</summary>
public sealed class DemoOffTests : IClassFixture<DemoOffApiFactory>
{
    private readonly DemoOffApiFactory _factory;

    public DemoOffTests(DemoOffApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public void Demo_routes_are_not_mapped()
    {
        using var _ = _factory.CreateClient();
        var patterns = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Select(e => e.RoutePattern.RawText ?? string.Empty)
            .ToList();

        patterns.Should().Contain("api/auth/portal/login");
        patterns.Should().NotContain(p => p.StartsWith("api/auth/demo", StringComparison.Ordinal));
    }
}

/// <summary>
/// <c>Auth:CrossSiteCookies</c> (MASTER_PLAN.md section 5.2): when the front ends and the API are on different sites, the
/// refresh cookie is SameSite=None and Partitioned, still HttpOnly and Secure, and it is cleared in the same form.
/// </summary>
public sealed class CrossSiteCookieTests : IClassFixture<CrossSiteCookiesApiFactory>
{
    private readonly CrossSiteCookiesApiFactory _factory;

    public CrossSiteCookieTests(CrossSiteCookiesApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Console_login_refresh_and_logout_use_a_partitioned_cross_site_cookie()
    {
        await _factory.SeedAsync(s => s.AddUser("crosssite.analyst@example.org", RoleConstants.OperationsAnalyst));
        var client = _factory.CreateClient();

        var login = await client.PostAsJsonAsync("/api/auth/console/login", new { userNameOrEmail = "crosssite.analyst@example.org", password = AccountSeeder.Password });
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var issued = CrossSiteCookie(login);
        issued.Path.ToString().Should().Be(RefreshCookies.Path);

        using var refreshRequest = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh") { Content = JsonContent.Create(new { app = "console" }) };
        refreshRequest.Headers.Add("Cookie", $"{RefreshCookies.ConsoleName}={issued.Value}");
        var refresh = await client.SendAsync(refreshRequest);
        refresh.StatusCode.Should().Be(HttpStatusCode.OK);
        var rotated = CrossSiteCookie(refresh);
        rotated.Value.ToString().Should().NotBe(issued.Value.ToString());

        using var body = JsonDocument.Parse(await refresh.Content.ReadAsStringAsync());
        using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout") { Content = JsonContent.Create(new { app = "console" }) };
        logout.Headers.Authorization = new AuthenticationHeaderValue("Bearer", body.RootElement.GetProperty("data").GetProperty("accessToken").GetString());
        logout.Headers.Add("Cookie", $"{RefreshCookies.ConsoleName}={rotated.Value}");
        var loggedOut = await client.SendAsync(logout);
        loggedOut.StatusCode.Should().Be(HttpStatusCode.OK);
        CrossSiteCookie(loggedOut).Expires.Should().BeBefore(DateTimeOffset.UtcNow);
    }

    /// <summary>The console refresh cookie in the response, checked for the cross-site attributes.</summary>
    private static SetCookieHeaderValue CrossSiteCookie(HttpResponseMessage response)
    {
        var raw = response.Headers.GetValues("Set-Cookie").Single(v => v.StartsWith($"{RefreshCookies.ConsoleName}=", StringComparison.Ordinal));
        raw.Split(';').Select(a => a.Trim()).Should().Contain(a => a.Equals("Partitioned", StringComparison.OrdinalIgnoreCase));

        var cookie = SetCookieHeaderValue.Parse(raw);
        cookie.SameSite.Should().Be(Microsoft.Net.Http.Headers.SameSiteMode.None);
        cookie.HttpOnly.Should().BeTrue();
        cookie.Secure.Should().BeTrue();
        return cookie;
    }
}
