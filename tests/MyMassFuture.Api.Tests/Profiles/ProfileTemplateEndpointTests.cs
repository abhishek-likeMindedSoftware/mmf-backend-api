using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Profiles;

/// <summary>
/// Who may use the profile template, library and lookup endpoints (DHE_CONSOLE_PLAN.md sections 7.3 and 8.3):
/// every console role views, administrators edit, college users see only their own published claim questions.
/// </summary>
public sealed class ProfileTemplateEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Templates = "/api/console/profile-templates";
    private const string Reason = "Approved by the program office for Fall 2027.";

    private readonly AuthApiFactory _factory;

    public ProfileTemplateEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData(RoleConstants.ProgramAdministrator, "admin_profile")]
    [InlineData(RoleConstants.SuperAdministrator, "super_profile")]
    public async Task Administrators_create_templates(string role, string code)
    {
        var response = await CreateAsync(TestTokens.Staff(role), code);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var data = (await Body(response)).GetProperty("data");
        data.GetProperty("code").GetString().Should().Be(code);
        data.GetProperty("status").GetString().Should().Be("Draft");
        data.GetProperty("actions").GetArrayLength().Should().BeGreaterThan(0);
        data.TryGetProperty("library", out _).Should().BeTrue();
    }

    [Fact]
    public async Task An_analyst_views_but_cannot_edit()
    {
        var analyst = TestTokens.Staff(RoleConstants.OperationsAnalyst);
        var id = await CreatedIdAsync("analyst_view_profile");

        (await Send(HttpMethod.Get, Templates, analyst)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, $"{Templates}/{id}", analyst)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, $"{Templates}/{id}/history", analyst)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, $"{Templates}/{id}/preview?lang=es", analyst)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await CreateAsync(analyst, "analyst_profile")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Post, $"{Templates}/{id}/publish", analyst, new { reason = Reason })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Post, $"{Templates}/{id}/retire", analyst, new { reason = Reason })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Post, $"{Templates}/{id}/new-version", analyst)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Post, "/api/console/profile-questions", analyst, new { item = new { questionKey = "x" }, reason = Reason }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_college_user_gets_404_for_templates_outside_its_scope()
    {
        var college = CollegeToken();
        var id = await CreatedIdAsync("college_scope_profile");

        var list = await Send(HttpMethod.Get, Templates, college);
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Body(list)).GetProperty("data").GetProperty("items").EnumerateArray()
            .Should().NotContain(t => t.GetProperty("id").GetGuid() == id);
        (await Send(HttpMethod.Get, $"{Templates}/{id}", college)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Get, $"{Templates}/{id}/preview", college)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Get, $"{Templates}/{id}/history", college)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_library_and_student_picker_are_for_staff_and_lookups_for_every_console_role()
    {
        await _factory.SeedAsync(_ => 0);
        var college = CollegeToken();
        var analyst = TestTokens.Staff(RoleConstants.OperationsAnalyst);

        (await Send(HttpMethod.Get, "/api/console/profile-sections", college)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Get, "/api/console/profile-questions", college)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Get, "/api/console/students/lookup?q=Santos", college)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Get, "/api/console/lookups", college)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await Send(HttpMethod.Get, "/api/console/profile-sections", analyst)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, "/api/console/profile-questions", analyst)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, "/api/console/students/lookup?q=Santos", analyst)).StatusCode.Should().Be(HttpStatusCode.OK);
        var lookups = (await Body(await Send(HttpMethod.Get, "/api/console/lookups", analyst))).GetProperty("data");
        lookups.TryGetProperty("choiceCategories", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Signed_out_callers_and_portal_users_are_refused()
    {
        await _factory.SeedAsync(_ => 0);

        (await Send(HttpMethod.Get, Templates, token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Send(HttpMethod.Get, Templates, TestTokens.Student())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Get, "/api/console/lookups", TestTokens.Student())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData(RoleConstants.ProgramAdministrator)]
    [InlineData(RoleConstants.OperationsAnalyst)]
    public async Task Staff_check_preview_answers(string role)
    {
        var id = await CreatedIdAsync($"check_{role.ToLowerInvariant()}");

        var response = await Send(HttpMethod.Post, $"{Templates}/{id}/preview/check", TestTokens.Staff(role), CheckBody());

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var data = (await Body(response)).GetProperty("data");
        data.GetProperty("errors").GetArrayLength().Should().Be(0);
        data.TryGetProperty("calculated", out _).Should().BeTrue();
    }

    [Fact]
    public async Task The_preview_check_has_the_preview_scope()
    {
        var id = await CreatedIdAsync("check_scope_profile");

        (await Send(HttpMethod.Post, $"{Templates}/{id}/preview/check", CollegeToken(), CheckBody())).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Post, $"{Templates}/{id}/preview/check", token: null, CheckBody())).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Send(HttpMethod.Post, $"{Templates}/{id}/preview/check", TestTokens.Student(), CheckBody())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Post, $"{Templates}/{Guid.NewGuid()}/preview/check", TestTokens.Staff(RoleConstants.OperationsAnalyst), CheckBody()))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static object CheckBody() => new
    {
        lang = "en",
        studentId = (Guid?)null,
        values = new Dictionary<string, object?> { ["anything"] = "value" },
        entries = new Dictionary<string, object[]> { ["some_section"] = [new { id = "entry-1", values = new { } }] },
    };

    private static string CollegeToken() =>
        TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });

    private async Task<Guid> CreatedIdAsync(string code)
    {
        var response = await CreateAsync(TestTokens.Staff(RoleConstants.ProgramAdministrator), code);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await Body(response)).GetProperty("data").GetProperty("id").GetGuid();
    }

    private async Task<HttpResponseMessage> CreateAsync(string token, string code)
    {
        await _factory.SeedAsync(_ => 0);
        return await Send(HttpMethod.Post, Templates, token, new
        {
            code,
            name = "Test profile",
            purpose = "Profile",
            audience = "Guardian",
            sectionIds = Array.Empty<Guid>(),
        });
    }

    private async Task<HttpResponseMessage> Send(HttpMethod method, string url, string? token, object? body = null)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(method, url);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await client.SendAsync(request);
    }

    private static async Task<JsonElement> Body(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
}
