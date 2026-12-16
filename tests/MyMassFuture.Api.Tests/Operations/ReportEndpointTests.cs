using System.Net;
using System.Net.Http.Headers;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Reports;

namespace MyMassFuture.Api.Tests.Operations;

/// <summary>
/// Who may run the standard reports (<c>GET /api/console/reports</c> and <c>/{code}</c>): every staff role runs all six; a college
/// user runs the three college reports and gets 404 for the others. Students and preview tokens get 403, anonymous callers 401.
/// </summary>
public sealed class ReportEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Reports = "/api/console/reports";
    private const string TermCode = "FA2027";

    private readonly AuthApiFactory _factory;

    public ReportEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    public static TheoryData<string> StaffRoles =>
        [RoleConstants.SuperAdministrator, RoleConstants.ProgramAdministrator, RoleConstants.OperationsAnalyst, RoleConstants.ReadOnly];

    [Theory]
    [MemberData(nameof(StaffRoles))]
    public async Task Every_staff_role_lists_runs_and_downloads_the_reports(string role)
    {
        await SeedTermAndCollegeAsync();
        var token = TestTokens.Staff(role);

        (await Get(Reports, token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Get($"{Reports}/{ReportCodes.Participation}", token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Get($"{Reports}/{ReportCodes.ExceptionsAging}?term={TermCode}", token)).StatusCode.Should().Be(HttpStatusCode.OK);

        var csv = await Get($"{Reports}/{ReportCodes.OffersByInstitution}?format=csv", token);
        csv.StatusCode.Should().Be(HttpStatusCode.OK);
        csv.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");

        (await Get($"{Reports}/{ReportCodes.ClaimsActivity}?from=2026-12-10&to=2026-12-01", token)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Get($"{Reports}/{ReportCodes.ClaimsActivity}?format=pdf", token)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Get($"{Reports}/no-such-report", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_college_user_runs_the_college_reports_and_the_others_are_not_found()
    {
        var collegeId = await SeedTermAndCollegeAsync();
        var token = College(collegeId);

        (await Get(Reports, token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Get($"{Reports}/{ReportCodes.InstitutionActivity}", token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Get($"{Reports}/{ReportCodes.ClaimsActivity}?format=xlsx", token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Get($"{Reports}/{ReportCodes.Participation}", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Get($"{Reports}/{ReportCodes.OfferFileStatus}?format=csv", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // No college on the token: nothing to report on.
        (await Get(Reports, TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser]))).StatusCode
            .Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Students_and_preview_tokens_get_403_and_anonymous_callers_401()
    {
        await SeedTermAndCollegeAsync();
        var url = $"{Reports}/{ReportCodes.ClaimsActivity}";

        foreach (var path in new[] { Reports, url })
        {
            (await Get(path, TestTokens.Student())).StatusCode.Should().Be(HttpStatusCode.Forbidden, path);
            (await Get(path, TestTokens.Preview(Guid.NewGuid()))).StatusCode.Should().Be(HttpStatusCode.Forbidden, path);
            (await Get(path, token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, path);
        }
    }

    private static string College(Guid institutionId) =>
        TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = institutionId.ToString() });

    /// <summary>A current term and Salem State, added once per test class (the database is shared by its tests).</summary>
    private async Task<Guid> SeedTermAndCollegeAsync()
    {
        await _factory.SeedAsync(s =>
        {
            if (!s.Context.Terms.Any())
            {
                s.Context.Terms.Add(new Term
                {
                    Code = TermCode,
                    Name = "Fall 2027",
                    StartDate = new DateOnly(2027, 9, 1),
                    ClaimWindowOpensAt = new DateTime(2027, 1, 15, 5, 0, 0, DateTimeKind.Utc),
                    ClaimDeadlineAt = new DateTime(2027, 5, 2, 3, 59, 0, DateTimeKind.Utc),
                    IsCurrent = true,
                });
                s.AddInstitution();
            }

            return 0;
        });

        return await _factory.SeedAsync(s => s.Context.Institutions.Where(i => i.Code == "SSU").Select(i => i.Id).Single());
    }

    private async Task<HttpResponseMessage> Get(string url, string? token)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.SendAsync(request);
    }
}
