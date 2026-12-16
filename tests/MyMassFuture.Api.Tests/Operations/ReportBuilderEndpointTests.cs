using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Reports;

namespace MyMassFuture.Api.Tests.Operations;

/// <summary>
/// Who may use the report builder and saved reports (<c>/api/console/report-builder/*</c>, <c>/api/console/saved-reports</c>):
/// every console role, with datasets by role (a college user gets 404 for staff datasets). Students and preview tokens get 403,
/// anonymous callers 401.
/// </summary>
public sealed class ReportBuilderEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Datasets = "/api/console/report-builder/datasets";
    private const string Query = "/api/console/report-builder/query";
    private const string Saved = "/api/console/saved-reports";

    private readonly AuthApiFactory _factory;

    public ReportBuilderEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    public static TheoryData<string> StaffRoles =>
        [RoleConstants.SuperAdministrator, RoleConstants.ProgramAdministrator, RoleConstants.OperationsAnalyst, RoleConstants.ReadOnly];

    private static ReportBuilderQuery ClaimsByStatus(string dataset = ReportDatasets.Claims) => new()
    {
        Dataset = dataset,
        Rows = [dataset == ReportDatasets.Students ? "district" : "status"],
        Values = [new ReportValueDef { Aggregate = ReportAggregates.Count }],
    };

    [Theory]
    [MemberData(nameof(StaffRoles))]
    public async Task Every_staff_role_lists_datasets_and_runs_queries(string role)
    {
        await _factory.SeedAsync(_ => 0);
        var token = TestTokens.Staff(role);

        (await Send(HttpMethod.Get, Datasets, token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Post, Query, token, ClaimsByStatus())).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Post, Query, token, ClaimsByStatus(ReportDatasets.Students))).StatusCode.Should().Be(HttpStatusCode.OK);

        var csv = await Send(HttpMethod.Post, $"{Query}?format=csv", token, ClaimsByStatus());
        csv.StatusCode.Should().Be(HttpStatusCode.OK);
        csv.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");

        (await Send(HttpMethod.Post, $"{Query}?format=pdf", token, ClaimsByStatus())).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var unknown = ClaimsByStatus();
        unknown.Rows = ["sasidLast4"];
        (await Send(HttpMethod.Post, Query, token, unknown)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Send(HttpMethod.Get, $"{Saved}/{Guid.NewGuid()}", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Delete, $"{Saved}/{Guid.NewGuid()}", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_college_user_queries_claims_and_staff_datasets_are_not_found()
    {
        await _factory.SeedAsync(_ => 0);
        var college = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });

        (await Send(HttpMethod.Get, Datasets, college)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Post, Query, college, ClaimsByStatus())).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Post, Query, college, ClaimsByStatus(ReportDatasets.Students))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Students_and_preview_tokens_get_403_and_anonymous_callers_401()
    {
        var tokens = new[] { TestTokens.Student(), TestTokens.Preview(Guid.NewGuid()) };
        var calls = new (HttpMethod Method, string Url, object? Body)[]
        {
            (HttpMethod.Get, Datasets, null),
            (HttpMethod.Post, Query, ClaimsByStatus()),
            (HttpMethod.Get, $"{Saved}/{Guid.NewGuid()}", null),
            (HttpMethod.Post, Saved, new SaveReportRequest { Name = "x", Definition = ClaimsByStatus() }),
            (HttpMethod.Put, $"{Saved}/{Guid.NewGuid()}", new SaveReportRequest { Name = "x", Definition = ClaimsByStatus() }),
            (HttpMethod.Delete, $"{Saved}/{Guid.NewGuid()}", null),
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
