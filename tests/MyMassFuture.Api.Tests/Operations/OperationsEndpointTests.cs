using System.Net;
using System.Net.Http.Headers;
using System.Text;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Api.Tests.Operations;

/// <summary>
/// Who may use the B5 and B6 endpoints: offer files and the work queue are for Program Administrators and Operations Analysts,
/// Student 360 and its tabs for DHE staff (edit contact for staff operators, unlink for Program Administrators), and record linking for student accounts.
/// </summary>
public sealed class OperationsEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string OfferFiles = "/api/console/offer-files";
    private const string WorkItems = "/api/console/work-items";
    private const string Students = "/api/console/students";
    private const string Link = "/api/portal/link";
    private const string Reason = "{\"reason\":\"Checked with the student by phone today.\"}";

    private readonly AuthApiFactory _factory;

    public OperationsEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    public static TheoryData<string> Operators => [RoleConstants.SuperAdministrator, RoleConstants.ProgramAdministrator, RoleConstants.OperationsAnalyst];

    [Theory]
    [MemberData(nameof(Operators))]
    public async Task Staff_operators_open_offer_files_and_the_work_queue(string role)
    {
        await _factory.SeedAsync(_ => 0);
        var token = TestTokens.Staff(role);

        foreach (var url in new[] { OfferFiles, $"{OfferFiles}/values?field=status", WorkItems, $"{WorkItems}/counts", $"{WorkItems}/values?field=type" })
        {
            (await Send(HttpMethod.Get, url, token)).StatusCode.Should().Be(HttpStatusCode.OK, url);
        }

        (await Send(HttpMethod.Get, $"{OfferFiles}/{Guid.NewGuid()}", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Get, $"{OfferFiles}/{Guid.NewGuid()}/records", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Get, $"{WorkItems}/{Guid.NewGuid()}", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Read_only_institution_and_student_callers_get_403()
    {
        var college = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });
        var id = Guid.NewGuid();
        var calls = new (HttpMethod Method, string Url)[]
        {
            (HttpMethod.Get, OfferFiles), (HttpMethod.Get, $"{OfferFiles}/{id}"), (HttpMethod.Post, $"{OfferFiles}/{id}/validate"),
            (HttpMethod.Post, $"{OfferFiles}/{id}/publish"), (HttpMethod.Get, $"{OfferFiles}/{id}/publish-preview"),
            (HttpMethod.Put, $"/api/console/offer-file-records/{id}"),
            (HttpMethod.Get, WorkItems), (HttpMethod.Get, $"{WorkItems}/counts"), (HttpMethod.Post, $"{WorkItems}/assign"),
            (HttpMethod.Post, $"{WorkItems}/{id}/resolve"), (HttpMethod.Post, $"{Students}/{id}/unlock"), (HttpMethod.Post, $"{Students}/{id}/link"),
            (HttpMethod.Put, $"{Students}/{id}/contact"), (HttpMethod.Put, $"{Students}/{id}/record"),
        };

        foreach (var (method, url) in calls)
        {
            foreach (var token in new[] { TestTokens.Staff(RoleConstants.ReadOnly), college, TestTokens.Student() })
            {
                (await Send(method, url, token, "{}")).StatusCode.Should().Be(HttpStatusCode.Forbidden, $"{method} {url}");
            }

            (await Send(method, url, token: null, "{}")).StatusCode.Should().Be(HttpStatusCode.Unauthorized, $"{method} {url}");
        }
    }

    [Fact]
    public async Task Student_360_is_for_staff_and_unlink_for_Program_Administrators()
    {
        var studentId = await _factory.SeedAsync(s => s.AddStudent(null, LinkStatus.NotLinked, sasid: "1066660001").Id);

        (await Send(HttpMethod.Get, $"{Students}/{studentId}", TestTokens.Staff(RoleConstants.ReadOnly))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, $"{Students}/{studentId}/linking", TestTokens.Staff(RoleConstants.ReadOnly))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, $"{Students}/{Guid.NewGuid()}", TestTokens.Staff())).StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await Send(HttpMethod.Post, $"{Students}/{studentId}/unlink", TestTokens.Staff(RoleConstants.OperationsAnalyst), Reason))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Post, $"{Students}/{studentId}/unlink", TestTokens.Staff(RoleConstants.ProgramAdministrator), Reason))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Send(HttpMethod.Post, $"{Students}/{studentId}/unlock", TestTokens.Staff(), Reason)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Send(HttpMethod.Post, $"{Students}/{Guid.NewGuid()}/unlock", TestTokens.Staff(), Reason)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Student_360_tabs_are_for_staff_and_edit_contact_and_record_for_staff_operators()
    {
        var studentId = await _factory.SeedAsync(s => s.AddStudent(null, LinkStatus.NotLinked, sasid: "1066660002").Id);
        var college = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });
        const string ShortReason = "{\"preferredLanguage\":\"en\",\"reason\":\"short\"}";

        foreach (var tab in new[] { "profile", "offers", "offers/values?field=status", "claims", "guardians", "corrections", "tasks-documents", "messages", "history?page=1" })
        {
            (await Send(HttpMethod.Get, $"{Students}/{studentId}/{tab}", TestTokens.Staff(RoleConstants.ReadOnly))).StatusCode.Should().Be(HttpStatusCode.OK, tab);
            (await Send(HttpMethod.Get, $"{Students}/{Guid.NewGuid()}/{tab}", TestTokens.Staff())).StatusCode.Should().Be(HttpStatusCode.NotFound, tab);
            (await Send(HttpMethod.Get, $"{Students}/{studentId}/{tab}", college)).StatusCode.Should().Be(HttpStatusCode.Forbidden, tab);
            (await Send(HttpMethod.Get, $"{Students}/{studentId}/{tab}", TestTokens.Student())).StatusCode.Should().Be(HttpStatusCode.Forbidden, tab);
            (await Send(HttpMethod.Get, $"{Students}/{studentId}/{tab}", token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, tab);
        }

        (await Send(HttpMethod.Put, $"{Students}/{studentId}/contact", TestTokens.Staff(RoleConstants.ReadOnly), ShortReason))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Put, $"{Students}/{studentId}/contact", TestTokens.Staff(RoleConstants.OperationsAnalyst), ShortReason))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Send(HttpMethod.Put, $"{Students}/{Guid.NewGuid()}/contact", TestTokens.Staff(RoleConstants.ProgramAdministrator), ShortReason))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        const string RecordShortReason =
            "{\"firstName\":\"Ana\",\"lastName\":\"Lee\",\"dateOfBirth\":\"2008-05-14\",\"highSchoolCode\":\"00000000\",\"graduationYear\":2027," +
            "\"addressLine1\":\"1 Main St\",\"city\":\"Salem\",\"state\":\"MA\",\"postalCode\":\"01970\",\"reason\":\"short\"}";
        (await Send(HttpMethod.Put, $"{Students}/{studentId}/record", TestTokens.Staff(RoleConstants.ReadOnly), RecordShortReason))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Put, $"{Students}/{studentId}/record", TestTokens.Staff(RoleConstants.OperationsAnalyst), RecordShortReason))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Send(HttpMethod.Put, $"{Students}/{Guid.NewGuid()}/record", TestTokens.Staff(RoleConstants.ProgramAdministrator), RecordShortReason))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Upload_takes_multipart_from_staff_operators_only()
    {
        await _factory.SeedAsync(_ => 0);

        // The test database has no term, so an allowed caller reaches a 400, and others never get that far.
        (await Upload(TestTokens.Staff())).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Upload(TestTokens.Staff(RoleConstants.ReadOnly))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Linking_is_for_student_accounts()
    {
        var account = TestTokens.Create(AppNames.Portal, [RoleConstants.Student]);
        var guardian = TestTokens.Create(AppNames.Portal, [RoleConstants.Guardian]);
        const string Empty = "{\"firstName\":\"\",\"lastName\":\"\",\"dateOfBirth\":\"2009-01-01\",\"email\":\"\"}";

        (await Send(HttpMethod.Post, $"{Link}/find", account, Empty)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        foreach (var token in new[] { TestTokens.Staff(), guardian })
        {
            (await Send(HttpMethod.Post, $"{Link}/find", token, Empty)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await Send(HttpMethod.Post, $"{Link}/questions", token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await Send(HttpMethod.Post, $"{Link}/verify", token, "{}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await Send(HttpMethod.Get, $"{Link}/summary", token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        (await Send(HttpMethod.Post, $"{Link}/find", token: null, Empty)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private async Task<HttpResponseMessage> Upload(string token)
    {
        using var client = _factory.CreateClient();
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes("sasid\n1"));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        form.Add(file, "file", "offers.csv");
        form.Add(new StringContent("FA2027"), "termCode");
        using var request = new HttpRequestMessage(HttpMethod.Post, OfferFiles) { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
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
