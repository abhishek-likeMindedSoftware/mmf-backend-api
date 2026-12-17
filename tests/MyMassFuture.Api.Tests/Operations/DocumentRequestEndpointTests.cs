using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Records;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Api.Tests.Operations;

/// <summary>
/// Who may use document requests (<c>/api/console/document-requests</c>) and open student files (<c>/api/console/documents/{id}/file</c>):
/// every staff role and college users look (a college sees only its own: another college's request is 404); Read-only staff cannot
/// ask for a document (403). Students and preview tokens get 403, anonymous callers 401.
/// </summary>
public sealed class DocumentRequestEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Requests = "/api/console/document-requests";
    private const string Documents = "/api/console/documents";

    private readonly AuthApiFactory _factory;

    public DocumentRequestEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    public static TheoryData<string> StaffRoles =>
        [RoleConstants.SuperAdministrator, RoleConstants.ProgramAdministrator, RoleConstants.OperationsAnalyst, RoleConstants.ReadOnly];

    private static string College(Guid institutionId) =>
        TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = institutionId.ToString() });

    [Theory]
    [MemberData(nameof(StaffRoles))]
    public async Task Every_staff_role_pages_filters_and_exports_the_grid(string role)
    {
        await _factory.SeedAsync(_ => 0);
        var token = TestTokens.Staff(role);

        (await Send(HttpMethod.Get, Requests, token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, $"{Requests}/values?field=status", token)).StatusCode.Should().Be(HttpStatusCode.OK);
        var csv = await Send(HttpMethod.Get, $"{Requests}/export?format=csv", token);
        csv.StatusCode.Should().Be(HttpStatusCode.OK);
        csv.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");
        (await Send(HttpMethod.Get, $"{Requests}/{Guid.NewGuid()}", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Get, $"{Documents}/{Guid.NewGuid()}/file", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Get, $"{Documents}/{Guid.NewGuid()}/file-link", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(RoleConstants.SuperAdministrator, HttpStatusCode.OK)]
    [InlineData(RoleConstants.ProgramAdministrator, HttpStatusCode.OK)]
    [InlineData(RoleConstants.OperationsAnalyst, HttpStatusCode.OK)]
    [InlineData(RoleConstants.ReadOnly, HttpStatusCode.Forbidden)]
    public async Task The_student_picker_is_for_staff_who_can_ask_for_a_document(string role, HttpStatusCode expected)
    {
        await _factory.SeedAsync(_ => 0);

        (await Send(HttpMethod.Get, $"{Requests}/students?search=a", TestTokens.Staff(role))).StatusCode.Should().Be(expected);
    }

    [Fact]
    public async Task The_student_picker_opens_for_a_college_and_not_for_students_or_anonymous_callers()
    {
        await _factory.SeedAsync(_ => 0);

        (await Send(HttpMethod.Get, $"{Requests}/students", College(Guid.NewGuid()))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, $"{Requests}/students", TestTokens.Student())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Get, $"{Requests}/students", token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_college_opens_its_own_request_and_another_colleges_request_is_not_found()
    {
        var (requestId, collegeId) = await _factory.SeedAsync(s =>
        {
            var college = s.AddInstitution("DRQ");
            college.Slug = "document-request-college";
            var student = s.AddStudent(null, LinkStatus.LinkedByDhe, sasid: "1088880001");
            var request = new DocumentRequest
            {
                Id = Guid.NewGuid(), StudentId = student.Id, InstitutionId = college.Id, Title = "Housing form",
                Status = DocumentRequestStatus.Requested, RequestedAt = DateTime.UtcNow,
            };
            s.Context.DocumentRequests.Add(request);
            return (request.Id, college.Id);
        });

        var own = await Send(HttpMethod.Get, $"{Requests}/{requestId}", College(collegeId));
        own.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, $"{Requests}/{requestId}", College(Guid.NewGuid()))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Post, $"{Requests}/{requestId}/accept", College(Guid.NewGuid()))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Get, $"{Requests}/{requestId}", TestTokens.Staff(RoleConstants.ReadOnly))).StatusCode.Should().Be(HttpStatusCode.OK);

        // Nothing uploaded yet: there is nothing to accept.
        (await Send(HttpMethod.Post, $"{Requests}/{requestId}/accept", College(collegeId))).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Read_only_staff_cannot_ask_for_a_document()
    {
        await _factory.SeedAsync(_ => 0);
        var body = new CreateDocumentRequestRequest("1088880002", "Immunization record", null, null);

        (await Send(HttpMethod.Post, Requests, TestTokens.Staff(RoleConstants.ReadOnly), body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Post, Requests, TestTokens.Staff(RoleConstants.OperationsAnalyst), body)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Students_and_preview_tokens_get_403_and_anonymous_callers_401()
    {
        var tokens = new[] { TestTokens.Student(), TestTokens.Preview(Guid.NewGuid()) };
        var id = Guid.NewGuid();
        var calls = new (HttpMethod Method, string Url, object? Body)[]
        {
            (HttpMethod.Get, Requests, null),
            (HttpMethod.Get, $"{Requests}/values?field=status", null),
            (HttpMethod.Get, $"{Requests}/export?format=csv", null),
            (HttpMethod.Get, $"{Requests}/{id}", null),
            (HttpMethod.Post, Requests, new CreateDocumentRequestRequest("1088880003", "Form", null, null)),
            (HttpMethod.Post, $"{Requests}/{id}/accept", null),
            (HttpMethod.Post, $"{Requests}/{id}/return", new ReturnDocumentRequest("The photo is too blurry to read.")),
            (HttpMethod.Get, $"{Requests}/{id}/file", null),
            (HttpMethod.Get, $"{Documents}/{id}/file", null),
            (HttpMethod.Get, $"{Documents}/{id}/file-link", null),
        };

        foreach (var (method, url, body) in calls)
        {
            foreach (var token in tokens)
            {
                (await Send(method, url, token, body)).StatusCode.Should().Be(HttpStatusCode.Forbidden, $"{method} {url}");
            }

            (await Send(method, url, token: null, body)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, $"{method} {url}");
        }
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
            request.Content = JsonContent.Create(body, body.GetType());
        }

        return await client.SendAsync(request);
    }
}
