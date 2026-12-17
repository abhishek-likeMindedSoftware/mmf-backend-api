using System.Net;
using System.Net.Http.Headers;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Operations;

/// <summary>
/// Who may open the Institution detail endpoints (<c>/api/console/institutions/{id}</c> and its tabs): every DHE staff role.
/// A college user gets 404, even for their own college; students get 403 and anonymous callers 401.
/// </summary>
public sealed class InstitutionDetailEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Root = "/api/console/institutions";

    private static readonly string[] Tabs =
    [
        "",
        "/programs",
        "/programs/values?field=credential",
        "/offers",
        "/offers/values?field=status",
        "/claims",
        "/claims/values?field=status",
        "/history",
    ];

    private readonly AuthApiFactory _factory;

    public InstitutionDetailEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    public static TheoryData<string> StaffRoles =>
        [RoleConstants.SuperAdministrator, RoleConstants.ProgramAdministrator, RoleConstants.OperationsAnalyst, RoleConstants.ReadOnly];

    [Theory]
    [MemberData(nameof(StaffRoles))]
    public async Task Every_staff_role_opens_the_detail_and_its_tabs(string role)
    {
        var salem = await SeedCollegeAsync();

        foreach (var tab in Tabs)
        {
            (await Send($"{Root}/{salem}{tab}", TestTokens.Staff(role))).StatusCode.Should().Be(HttpStatusCode.OK, tab);
        }
    }

    [Fact]
    public async Task An_unknown_college_is_404()
    {
        await SeedCollegeAsync();

        foreach (var tab in Tabs)
        {
            (await Send($"{Root}/{Guid.NewGuid()}{tab}", TestTokens.Staff(RoleConstants.OperationsAnalyst))).StatusCode
                .Should().Be(HttpStatusCode.NotFound, tab);
        }
    }

    [Fact]
    public async Task A_college_user_gets_404_even_for_their_own_college()
    {
        var salem = await SeedCollegeAsync();
        var college = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = salem.ToString() });

        foreach (var tab in Tabs)
        {
            (await Send($"{Root}/{salem}{tab}", college)).StatusCode.Should().Be(HttpStatusCode.NotFound, tab);
        }
    }

    [Fact]
    public async Task Students_get_403_and_anonymous_callers_401()
    {
        var salem = await SeedCollegeAsync();

        (await Send($"{Root}/{salem}", TestTokens.Student())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send($"{Root}/{salem}/programs", TestTokens.Create(AppNames.Portal, [RoleConstants.Guardian]))).StatusCode
            .Should().Be(HttpStatusCode.Forbidden);
        (await Send($"{Root}/{salem}", token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Salem State, added once per test class (the database is shared by its tests).</summary>
    private Task<Guid> SeedCollegeAsync() =>
        _factory.SeedAsync(s =>
        {
            var existing = s.Context.Institutions.Where(i => i.Code == "SSU").Select(i => i.Id).FirstOrDefault();
            return existing != Guid.Empty ? existing : s.AddInstitution().Id;
        });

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
