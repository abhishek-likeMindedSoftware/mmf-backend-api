using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Models.Auth;
using MyMassFuture.Application.Models.Content;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Services;
using MyMassFuture.Application.Services.Auth;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;

namespace MyMassFuture.Application.Tests.Auth;

/// <summary>Password rules, tokens and email templates.</summary>
public sealed class AuthBuildingBlockTests
{
    [Theory]
    [InlineData("abcdefghi1", true)]
    [InlineData("abcdefgh1", false)]
    [InlineData("abcdefghij", false)]
    [InlineData("1234567890", false)]
    [InlineData("Maya@Example.org1", true)]
    public void Password_needs_ten_characters_a_letter_and_a_number(string password, bool strong) =>
        AccountRules.IsStrongPassword(password, "maya@example.org").Should().Be(strong);

    [Fact]
    public void Password_may_not_be_the_email() =>
        AccountRules.IsStrongPassword("Maya.Santos1@example.org", "maya.santos1@example.org").Should().BeFalse();

    [Fact]
    public void Tokens_are_random_and_hashed_as_sha256_hex()
    {
        var first = SecureToken.Create();
        var second = SecureToken.Create();

        first.Should().HaveLength(43).And.NotBe(second).And.MatchRegex("^[A-Za-z0-9_-]+$");
        SecureToken.Hash(first).Should().HaveLength(64).And.Be(SecureToken.Hash(first)).And.NotBe(SecureToken.Hash(second));
    }

    [Fact]
    public async Task Access_token_validates_with_the_api_settings()
    {
        var clock = new FakeClock(DateTime.UtcNow);
        var jwt = new JwtSettings { Key = "unit-test-signing-key-0123456789-abcdefghij", Issuer = "MyMassFuture", Audience = "MyMassFuture.Apps" };
        var service = new TokenService(Options.Create(jwt), clock);
        var subject = new TokenSubject(Guid.NewGuid(), "erin.walsh@example.org", "erin.walsh@example.org",
            [RoleConstants.ProgramAdministrator, RoleConstants.ReadOnly], null, null, null);

        var token = service.CreateAccessToken(subject, AppNames.Console, Guid.NewGuid());

        var validation = await new JsonWebTokenHandler().ValidateTokenAsync(token.Token, new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(jwt.Key)),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        });
        validation.IsValid.Should().BeTrue();
        validation.ClaimsIdentity.FindAll(MmfClaimTypes.Role).Select(c => c.Value)
            .Should().BeEquivalentTo(RoleConstants.ProgramAdministrator, RoleConstants.ReadOnly);
        token.ExpiresAt.Should().Be(clock.UtcNow.AddMinutes(jwt.AccessTokenMinutes));
    }

    [Fact]
    public async Task Email_merge_fields_are_filled_and_html_encoded_in_the_body()
    {
        var composer = new EmailComposer(new FakeContent(("verify_email", "en", new EmailTemplateView("Hi {{display_name}}", "<p>{{ display_name }}: {{action_link}} {{unknown}}</p>"))));

        var message = await composer.ComposeAsync("verify_email", "en", "maya@example.org",
            new Dictionary<string, string> { ["display_name"] = "Maya <b>", ["action_link"] = "https://x.test/?a=1&b=2" }, default);

        message.Subject.Should().Be("Hi Maya <b>");
        message.HtmlBody.Should().Be("<p>Maya &lt;b&gt;: https://x.test/?a=1&amp;b=2 </p>");
    }

    [Fact]
    public async Task Email_falls_back_to_english_and_throws_when_no_template_is_published()
    {
        var composer = new EmailComposer(new FakeContent(("password_reset", "en", new EmailTemplateView("Reset", "<p>Reset</p>"))));

        (await composer.ComposeAsync("password_reset", "es", "maya@example.org", new Dictionary<string, string>(), default)).Subject.Should().Be("Reset");
        var missing = () => composer.ComposeAsync("verify_email", "es", "maya@example.org", new Dictionary<string, string>(), default);
        await missing.Should().ThrowAsync<InvalidOperationException>();
    }

    private sealed class FakeContent : IContentRepository
    {
        private readonly (string Code, string Language, EmailTemplateView View)[] _templates;

        public FakeContent(params (string Code, string Language, EmailTemplateView View)[] templates)
        {
            _templates = templates;
        }

        public Task<EmailTemplateView?> GetPublishedEmailTemplateAsync(string code, string language, CancellationToken cancellationToken) =>
            Task.FromResult(_templates.Where(t => t.Code == code && t.Language == language).Select(t => (EmailTemplateView?)t.View).FirstOrDefault());
    }
}
