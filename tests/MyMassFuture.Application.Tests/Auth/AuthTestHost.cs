using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Auth;
using MyMassFuture.Application.Services;
using MyMassFuture.Application.Services.Auth;
using MyMassFuture.Application.Services.Users;
using MyMassFuture.Application.Tests.Data;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Auditing;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.Enums;
using MyMassFuture.TestSupport;

namespace MyMassFuture.Application.Tests.Auth;

/// <summary>
/// The real auth services, repositories and DbContext on SQLite. Each <see cref="NewScope"/> is one request: its own
/// DbContext and audit context, with <see cref="CurrentUser"/> as the caller.
/// </summary>
public sealed class AuthTestHost : IDisposable
{
    public const string PortalUrl = "https://portal.test";
    public const string ConsoleUrl = "https://console.test";

    private static readonly PasswordHasher<AppUser> Hasher = new();

    public AuthTestHost()
    {
        Db = new SqliteTestDb();
    }

    public SqliteTestDb Db { get; }

    public FakeClock Clock => Db.Clock;

    /// <summary>The caller of the next scope. Anonymous (system) by default.</summary>
    public FakeCurrentUser CurrentUser { get; set; } = new();

    public RecordingEmailSender Email { get; } = new();

    public FakeAppEnvironment Environment { get; } = new();

    public JwtSettings Jwt { get; } = new()
    {
        Key = "unit-test-signing-key-0123456789-abcdefghij",
        Issuer = "MyMassFuture",
        Audience = "MyMassFuture.Apps",
    };

    public AuthSettings Auth { get; } = new();

    /// <summary>Seeds roles and templates, then whatever <paramref name="build"/> adds, in one save.</summary>
    public async Task<T> SeedAsync<T>(Func<AccountSeeder, T> build)
    {
        Db.CurrentUser = new FakeCurrentUser();
        Db.AuditContext = new AuditContext();
        await using var context = Db.NewContext();
        var seeder = new AccountSeeder(context);
        await seeder.SeedReferenceDataAsync();
        var result = build(seeder);
        await context.SaveChangesAsync();
        return result;
    }

    public Scope NewScope()
    {
        var audit = new AuditContext();
        Db.CurrentUser = CurrentUser;
        Db.AuditContext = audit;
        var context = Db.NewContext();

        var accounts = new AccountRepository(context);
        var unitOfWork = new UnitOfWork(context);
        var tokens = new TokenService(Options.Create(Jwt), Clock);
        var sessions = new AccountSessionFactory(accounts, tokens, Clock, CurrentUser, audit, Environment);
        var composer = new EmailComposer(new ContentRepository(context));

        return new Scope(
            context,
            new AuthService(accounts, unitOfWork, sessions, Hasher, Clock, CurrentUser, audit, Options.Create(Auth), Options.Create(Jwt), NullLogger<AuthService>.Instance),
            new AccountService(accounts, unitOfWork, sessions, Hasher, composer, Email, Clock, CurrentUser, audit, Options.Create(Auth),
                Options.Create(new AppLinkSettings { PortalUrl = PortalUrl, ConsoleUrl = ConsoleUrl })),
            new DemoAuthService(accounts, unitOfWork, sessions, Environment, Clock, audit),
            new UserService(accounts, new ReferenceRepository(context), unitOfWork, Hasher, Clock, CurrentUser, audit, NullLogger<UserService>.Instance));
    }

    /// <summary>Makes the session's access token the caller of the next scope, as the JWT middleware would.</summary>
    public void SignInAs<TUser>(AuthSession<TUser> session)
    {
        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(session.AccessToken);
        string? Claim(string type) => jwt.Claims.FirstOrDefault(c => c.Type == type)?.Value;
        Guid? GuidClaim(string type) => Guid.TryParse(Claim(type), out var id) ? id : null;

        var roles = jwt.Claims.Where(c => c.Type == MmfClaimTypes.Role).Select(c => c.Value).ToArray();
        CurrentUser = new FakeCurrentUser
        {
            IsAuthenticated = true,
            UserId = GuidClaim(MmfClaimTypes.Subject),
            UserName = Claim(MmfClaimTypes.Name),
            Email = Claim(MmfClaimTypes.Email),
            Roles = roles,
            App = Claim(MmfClaimTypes.App),
            SessionId = GuidClaim(MmfClaimTypes.SessionId),
            StudentId = GuidClaim(MmfClaimTypes.StudentId),
            GuardianId = GuidClaim(MmfClaimTypes.GuardianId),
            InstitutionId = GuidClaim(MmfClaimTypes.InstitutionId),
            ActorType = roles.Contains(RoleConstants.Student) ? ActorType.Student : ActorType.Staff,
        };
    }

    public void Dispose() => Db.Dispose();

    public sealed record Scope(TestDbContext Context, AuthService Auth, AccountService Account, DemoAuthService Demo, UserService Users) : IDisposable
    {
        public void Dispose() => Context.Dispose();
    }
}

/// <summary>Keeps every email "sent", and reads the token out of its link.</summary>
public sealed partial class RecordingEmailSender : INotificationSender
{
    public List<EmailMessage> Sent { get; } = [];

    /// <summary>The provider refuses every send.</summary>
    public bool Fails { get; set; }

    public Task<EmailSendResult> SendEmailAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        Sent.Add(message);
        return Task.FromResult(Fails ? EmailSendResult.Failure("Refused.") : EmailSendResult.Success());
    }

    public string LastToken() => Uri.UnescapeDataString(TokenInLink().Match(Sent[^1].HtmlBody).Groups[1].Value);

    [GeneratedRegex("token=([^\"&<]+)")]
    private static partial Regex TokenInLink();
}

public sealed class FakeAppEnvironment : IAppEnvironment
{
    public string EnvironmentName { get; set; } = "Development";

    public bool DemoEnabled { get; set; } = true;
}
