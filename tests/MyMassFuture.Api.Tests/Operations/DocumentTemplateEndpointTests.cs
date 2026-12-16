using System.Net;
using System.Net.Http.Headers;
using System.Text;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Operations;

/// <summary>
/// Who may use the Document templates endpoints (DHE_CONSOLE_PLAN.md section 8.3): every DHE staff role reads, downloads and
/// previews; Program and Super Administrators upload and publish; institution users and students are refused.
/// </summary>
public sealed class DocumentTemplateEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Templates = "/api/console/document-templates";

    private readonly AuthApiFactory _factory;

    public DocumentTemplateEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    public static TheoryData<string> StaffRoles =>
        [RoleConstants.SuperAdministrator, RoleConstants.ProgramAdministrator, RoleConstants.OperationsAnalyst, RoleConstants.ReadOnly];

    public static TheoryData<string> Administrators => [RoleConstants.SuperAdministrator, RoleConstants.ProgramAdministrator];

    [Theory]
    [MemberData(nameof(StaffRoles))]
    public async Task Staff_read_the_list_and_merge_fields_and_get_404_for_a_missing_template(string role)
    {
        await _factory.SeedAsync(_ => 0);
        var token = TestTokens.Staff(role);

        (await Send(HttpMethod.Get, Templates, token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, $"{Templates}/merge-fields", token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, $"{Templates}/{Guid.NewGuid()}/file", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Get, $"{Templates}/{Guid.NewGuid()}/preview", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [MemberData(nameof(Administrators))]
    public async Task Administrators_reach_upload_and_publish(string role)
    {
        await _factory.SeedAsync(_ => 0);
        var token = TestTokens.Staff(role);

        // A PDF is refused by the rules, so an allowed caller gets a 400 instead of a 403.
        (await Upload(token, "letter.pdf")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Send(HttpMethod.Post, $"{Templates}/{Guid.NewGuid()}/publish", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Analysts_read_only_staff_institution_users_and_students_cannot_upload_or_publish()
    {
        var college = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });

        foreach (var token in new[] { TestTokens.Staff(RoleConstants.OperationsAnalyst), TestTokens.Staff(RoleConstants.ReadOnly), college, TestTokens.Student() })
        {
            (await Upload(token, "letter.docx")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await Send(HttpMethod.Post, $"{Templates}/{Guid.NewGuid()}/publish", token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        foreach (var token in new[] { college, TestTokens.Student() })
        {
            foreach (var url in new[] { Templates, $"{Templates}/merge-fields", $"{Templates}/{Guid.NewGuid()}/file", $"{Templates}/{Guid.NewGuid()}/preview" })
            {
                (await Send(HttpMethod.Get, url, token)).StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
            }
        }

        (await Send(HttpMethod.Get, Templates, token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Upload(token: null, "letter.docx")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private async Task<HttpResponseMessage> Upload(string? token, string fileName)
    {
        using var client = _factory.CreateClient();
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes("not a word file"));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", fileName);
        form.Add(new StringContent("claim_receipt"), "code");
        form.Add(new StringContent("en"), "language");
        form.Add(new StringContent("Claim receipt"), "title");
        using var request = new HttpRequestMessage(HttpMethod.Post, Templates) { Content = form };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> Send(HttpMethod method, string url, string? token)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(method, url);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.SendAsync(request);
    }
}
