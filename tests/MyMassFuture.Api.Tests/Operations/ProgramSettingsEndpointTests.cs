using System.Net;
using System.Net.Http.Headers;
using System.Text;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Operations;

/// <summary>Who may use Program Settings (GET and PUT /api/console/settings): Program and Super Administrators only.</summary>
public sealed class ProgramSettingsEndpointTests : IClassFixture<AuthApiFactory>
{
    private const string Url = "/api/console/settings";

    private const string Settings =
        "{\"maxActiveClaims\":1,\"allowChangeSelection\":true,\"guardianConsentRequiredUnder18\":true,"
        + "\"reminderDaysBeforeDeadline\":[30,14,3,0],\"findRecordMaxAttempts\":2,\"identityQuestionsPerSet\":3,\"identityMaxFailedSets\":3,"
        + "\"inviteExpiryDays\":14,\"deliveryMaxAttempts\":5,\"uploadMaxMegabytes\":10,\"allowedUploadTypes\":[\"pdf\",\"png\"],"
        + "\"supportPhone\":\"(617) 555-0100\",\"supportEmail\":\"directadmissions@example.org\",\"assumptionFields\":[\"maxActiveClaims\"]}";

    private readonly AuthApiFactory _factory;

    public ProgramSettingsEndpointTests(AuthApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Only_administrators_read_and_change_the_settings()
    {
        await _factory.SeedAsync(_ => 0);
        var college = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });
        var body = Body("Confirmed the settings with DHE leadership.");

        (await Send(HttpMethod.Get, TestTokens.Staff(RoleConstants.ProgramAdministrator))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, TestTokens.Staff(RoleConstants.SuperAdministrator))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, TestTokens.Staff(RoleConstants.OperationsAnalyst))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Get, TestTokens.Staff(RoleConstants.ReadOnly))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Get, college)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Get, TestTokens.Student())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Get, token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        (await Send(HttpMethod.Put, TestTokens.Staff(RoleConstants.OperationsAnalyst), body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Put, TestTokens.Staff(RoleConstants.ReadOnly), body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Put, college, body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Put, token: null, json: body)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // A short reason gets past authorization and stops at the rules; a full request saves.
        (await Send(HttpMethod.Put, TestTokens.Staff(RoleConstants.ProgramAdministrator), Body("short"))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Send(HttpMethod.Put, TestTokens.Staff(RoleConstants.ProgramAdministrator), body)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Only_administrators_see_and_send_deadline_reminders()
    {
        await _factory.SeedAsync(_ => 0);
        const string status = Url + "/reminders";
        const string send = Url + "/reminders/send";
        var college = TestTokens.Create(AppNames.Console, [RoleConstants.InstitutionUser],
            new Dictionary<string, string> { [MmfClaimTypes.InstitutionId] = Guid.NewGuid().ToString() });

        (await Send(HttpMethod.Get, TestTokens.Staff(RoleConstants.ProgramAdministrator), url: status)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, TestTokens.Staff(RoleConstants.SuperAdministrator), url: status)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, TestTokens.Staff(RoleConstants.OperationsAnalyst), url: status)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Get, college, url: status)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Get, TestTokens.Student(), url: status)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Get, token: null, url: status)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        (await Send(HttpMethod.Post, TestTokens.Staff(RoleConstants.OperationsAnalyst), url: send)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Post, TestTokens.Staff(RoleConstants.ReadOnly), url: send)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Post, college, url: send)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Post, TestTokens.Student(), url: send)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Post, token: null, url: send)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // An administrator gets past authorization; whether anything is sent depends on the day, so only the outcome kind is checked.
        (await Send(HttpMethod.Post, TestTokens.Staff(RoleConstants.ProgramAdministrator), url: send)).StatusCode
            .Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.BadRequest);
    }

    private static string Body(string reason) => $"{{\"settings\":{Settings},\"reason\":\"{reason}\"}}";

    private async Task<HttpResponseMessage> Send(HttpMethod method, string? token, string? json = null, string url = Url)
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
