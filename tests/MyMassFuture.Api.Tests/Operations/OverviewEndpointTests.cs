using System.Net;
using System.Net.Http.Headers;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Operations;

/// <summary>
/// Who may open <c>GET /api/console/overview</c>: every console role (overview.view); institution users only with a college on the
/// token. Students and anonymous callers are turned away.
/// </summary>
public sealed class OverviewEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Overview = "/api/console/overview";
    private const string TermCode = "FA2027";

    private readonly AuthApiFactory _factory;

    public OverviewEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    public static TheoryData<string> StaffRoles =>
        [RoleConstants.SuperAdministrator, RoleConstants.ProgramAdministrator, RoleConstants.OperationsAnalyst, RoleConstants.ReadOnly];

    [Theory]
    [MemberData(nameof(StaffRoles))]
    public async Task Every_staff_role_opens_the_overview(string role)
    {
        await SeedTermAndCollegeAsync();

        (await Send(Overview, TestTokens.Staff(role))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send($"{Overview}?term={TermCode}", TestTokens.Staff(role))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send($"{Overview}?term=NOPE", TestTokens.Staff(role))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task An_institution_user_opens_it_for_their_college_only()
    {
        var collegeId = await SeedTermAndCollegeAsync();

        (await Send(Overview, College(collegeId))).StatusCode.Should().Be(HttpStatusCode.OK);

        // A college that does not exist (or no college at all) shows nothing.
        (await Send(Overview, College(Guid.NewGuid()))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(Overview, TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser]))).StatusCode
            .Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Students_get_403_and_anonymous_callers_401()
    {
        await SeedTermAndCollegeAsync();

        (await Send(Overview, TestTokens.Student())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(Overview, TestTokens.Create(AppNames.Portal, [RoleConstants.Guardian]))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(Overview, token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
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

    private async Task<HttpResponseMessage> Send(string url, string? token)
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
