using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Models.Auth;
using MyMassFuture.Application.Services;
using MyMassFuture.Application.Services.Auth;
using MyMassFuture.Application.Tests.Auth;
using MyMassFuture.Application.Tests.Data;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.DTOs.Auth;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>Staff "Impersonate" (MASTER_PLAN.md section 5.2): the console handoff, the portal session, its limits and its audit trail.</summary>
public sealed class ImpersonationServiceTests : IDisposable
{
    private const string MayaSasid = "1012345678";
    private const string JordanSasid = "1023456789";
    private const string PortalUrl = "https://portal.example.test";

    private static readonly JwtSettings Jwt = OperationsTestHost.Jwt;

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private sealed record Services(ImpersonationService Impersonation, AuthService Auth, AccountService Account, TestDbContext Context);

    /// <summary>The impersonation, auth and account services over a new context, with <paramref name="user"/> as the caller.</summary>
    private async Task<T> Run<T>(FakeCurrentUser user, Func<Services, Task<T>> act)
    {
        _host.Db.CurrentUser = user;
        await using var context = _host.Db.NewContext();
        var accounts = new AccountRepository(context);
        var unitOfWork = new UnitOfWork(context);
        var audit = _host.Db.AuditContext;
        var clock = _host.Db.Clock;
        var links = Options.Create(new AppLinkSettings { PortalUrl = PortalUrl, ConsoleUrl = "https://console.example.test" });
        var sessions = new AccountSessionFactory(accounts, new TokenService(Options.Create(Jwt), clock), clock, user, audit, new FakeAppEnvironment());
        var hasher = new PasswordHasher<AppUser>();
        var services = new Services(
            new ImpersonationService(accounts, new StudentRepository(context), unitOfWork, sessions, user, audit, clock,
                Options.Create(Jwt), links, NullLogger<ImpersonationService>.Instance),
            new AuthService(accounts, unitOfWork, sessions, hasher, clock, user, audit, Options.Create(new AuthSettings()), Options.Create(Jwt),
                NullLogger<AuthService>.Instance),
            new AccountService(accounts, unitOfWork, sessions, hasher, new EmailComposer(new ContentRepository(context)), new RecordingEmailSender(),
                clock, user, audit, Options.Create(new AuthSettings()), links),
            context);
        return await act(services);
    }

    private static string CodeOf(string url) => Uri.UnescapeDataString(url[(url.IndexOf("#code=", StringComparison.Ordinal) + "#code=".Length)..]);

    private Task<Guid> AccountOfAsync(Guid studentId) =>
        _host.Query(db => db.Students.Where(s => s.Id == studentId).Select(s => s.UserId!.Value).SingleAsync());

    /// <summary>Luis asks to impersonate Maya, and the portal redeems the code: the started session.</summary>
    private async Task<(FakeCurrentUser Luis, Guid Maya, AuthSession<MeDto> Session)> ImpersonateMayaAsync()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var maya = await _host.StudentIdAsync(MayaSasid);
        var started = await Run(luis, s => s.Impersonation.StartAsync(maya, default));
        started.Success.Should().BeTrue(started.Message);
        var redeemed = await Run(new FakeCurrentUser(), s => s.Impersonation.RedeemAsync(new ImpersonationRedeemRequest { Code = CodeOf(started.Data!.Url) }, default));
        redeemed.Success.Should().BeTrue(redeemed.Message);
        return (luis, maya, redeemed.Data!);
    }

    [Fact]
    public async Task Start_returns_a_portal_link_with_a_single_use_code_and_is_audited()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var maya = await _host.StudentIdAsync(MayaSasid);

        var result = await Run(luis, s => s.Impersonation.StartAsync(maya, default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Url.Should().StartWith($"{PortalUrl}/{ImpersonationService.PortalRoute}#code=");
        result.Data.ExpiresAt.Should().Be(_host.Db.Clock.UtcNow.AddSeconds(Jwt.ImpersonationHandoffSeconds));
        var stored = await _host.Query(db => db.AuthTokens.SingleAsync(t => t.Purpose == AuthTokenPurpose.ImpersonationHandoff));
        stored.TokenHash.Should().Be(SecureToken.Hash(CodeOf(result.Data.Url)));
        stored.ActorUserId.Should().Be(luis.UserId);
        stored.UserId.Should().Be(await AccountOfAsync(maya));
        var audit = await _host.Query(db => db.AuditLogs.SingleAsync(a => a.Action == ImpersonationService.AuditImpersonate));
        audit.EntityId.Should().Be(maya);
        audit.ActorUserId.Should().Be(luis.UserId);
    }

    [Fact]
    public async Task Start_refuses_read_only_and_institution_users_unlinked_records_and_unknown_students()
    {
        await _host.SeedAsync();
        var maya = await _host.StudentIdAsync(MayaSasid);
        var jordan = await _host.StudentIdAsync(JordanSasid);
        var luis = await _host.LuisAsync();

        (await Run(await _host.ReadOnlyAsync(), s => s.Impersonation.StartAsync(maya, default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await Run(await _host.InstitutionUserAsync(), s => s.Impersonation.StartAsync(maya, default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await Run(luis, s => s.Impersonation.StartAsync(jordan, default))).ErrorCode.Should().Be(LinkErrorCodes.StudentNotLinked);
        (await Run(luis, s => s.Impersonation.StartAsync(Guid.NewGuid(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Query(db => db.AuthTokens.CountAsync(t => t.Purpose == AuthTokenPurpose.ImpersonationHandoff))).Should().Be(0);
    }

    [Fact]
    public async Task Start_refuses_a_turned_off_student_account()
    {
        await _host.SeedAsync();
        var maya = await _host.StudentIdAsync(MayaSasid);
        var account = await AccountOfAsync(maya);
        await _host.Query(db => db.AppUsers.Where(u => u.Id == account).ExecuteUpdateAsync(u => u.SetProperty(x => x.IsActive, false)));

        var result = await Run(await _host.LuisAsync(), s => s.Impersonation.StartAsync(maya, default));

        result.ErrorCode.Should().Be(ErrorCodes.ImpersonationUnavailable);
    }

    [Fact]
    public async Task Redeem_signs_in_as_the_student_with_the_staff_user_as_the_actor()
    {
        var (luis, maya, session) = await ImpersonateMayaAsync();
        var account = await AccountOfAsync(maya);
        var endsAt = _host.Db.Clock.UtcNow.AddMinutes(Jwt.ImpersonationMinutes);
        var luisName = await _host.Query(db => db.AppUsers.Where(u => u.Id == luis.UserId).Select(u => u.DisplayName).SingleAsync());

        session.App.Should().Be(AppNames.Portal);
        session.RefreshTokenExpiresAt.Should().Be(endsAt);
        session.AccessTokenExpiresAt.Should().BeOnOrBefore(endsAt);
        session.User.UserId.Should().Be(account);
        session.User.IsPreview.Should().BeFalse();
        session.User.Impersonation.Should().Be(new MeImpersonationDto(luisName, endsAt));

        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(session.AccessToken);
        jwt.GetClaim(MmfClaimTypes.Subject).Value.Should().Be(account.ToString());
        jwt.GetClaim(MmfClaimTypes.StudentId).Value.Should().Be(maya.ToString());
        jwt.GetClaim(MmfClaimTypes.Scope).Value.Should().Be(TokenScopes.Impersonation);
        jwt.GetClaim(MmfClaimTypes.ImpersonatorId).Value.Should().Be(luis.UserId.ToString());
        jwt.GetClaim(MmfClaimTypes.Actor).Value.Should().Be(luis.UserName);

        (await _host.Query(db => db.RefreshTokens.SingleAsync(t => t.UserId == account && t.ImpersonatorUserId != null)))
            .ImpersonatorUserId.Should().Be(luis.UserId);
        var audit = await _host.Query(db => db.AuditLogs.SingleAsync(a => a.Action == "Auth.ImpersonationStarted"));
        audit.EntityId.Should().Be(account);
        audit.ActorType.Should().Be(ActorType.Staff);
        audit.ActorId.Should().Be($"staff:{luis.UserName}");
        audit.ActorUserId.Should().Be(luis.UserId);
        audit.ImpersonatedUserId.Should().Be(account);
    }

    [Fact]
    public async Task Redeem_takes_a_code_once_and_only_before_it_expires()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var maya = await _host.StudentIdAsync(MayaSasid);
        var first = CodeOf((await Run(luis, s => s.Impersonation.StartAsync(maya, default))).Data!.Url);
        var second = CodeOf((await Run(luis, s => s.Impersonation.StartAsync(maya, default))).Data!.Url);
        var anonymous = new FakeCurrentUser();

        (await Run(anonymous, s => s.Impersonation.RedeemAsync(new ImpersonationRedeemRequest { Code = first }, default))).Success.Should().BeTrue();
        (await Run(anonymous, s => s.Impersonation.RedeemAsync(new ImpersonationRedeemRequest { Code = first }, default)))
            .ErrorCode.Should().Be(AuthErrorCodes.TokenInvalid);

        _host.Db.Clock.Advance(TimeSpan.FromSeconds(Jwt.ImpersonationHandoffSeconds));
        (await Run(anonymous, s => s.Impersonation.RedeemAsync(new ImpersonationRedeemRequest { Code = second }, default)))
            .ErrorCode.Should().Be(AuthErrorCodes.TokenInvalid);
        (await Run(anonymous, s => s.Impersonation.RedeemAsync(new ImpersonationRedeemRequest { Code = "not-a-code" }, default)))
            .ErrorCode.Should().Be(AuthErrorCodes.TokenInvalid);
    }

    [Fact]
    public async Task Redeem_refuses_and_spends_the_code_when_the_staff_account_was_turned_off()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var maya = await _host.StudentIdAsync(MayaSasid);
        var code = CodeOf((await Run(luis, s => s.Impersonation.StartAsync(maya, default))).Data!.Url);
        await _host.Query(db => db.AppUsers.Where(u => u.Id == luis.UserId).ExecuteUpdateAsync(u => u.SetProperty(x => x.IsActive, false)));

        var result = await Run(new FakeCurrentUser(), s => s.Impersonation.RedeemAsync(new ImpersonationRedeemRequest { Code = code }, default));

        result.ErrorCode.Should().Be(AuthErrorCodes.TokenInvalid);
        (await _host.Query(db => db.AuthTokens.SingleAsync(t => t.Purpose == AuthTokenPurpose.ImpersonationHandoff))).UsedAt.Should().NotBeNull();
        (await _host.Query(db => db.RefreshTokens.CountAsync(t => t.ImpersonatorUserId == luis.UserId))).Should().Be(0);
    }

    [Fact]
    public async Task Refresh_keeps_the_impersonation_and_never_passes_its_end_time()
    {
        var (luis, _, session) = await ImpersonateMayaAsync();
        var endsAt = session.RefreshTokenExpiresAt;

        _host.Db.Clock.Advance(TimeSpan.FromMinutes(10));
        var refreshed = await Run(new FakeCurrentUser(), s => s.Auth.RefreshPortalAsync(session.RefreshToken, default));

        refreshed.Success.Should().BeTrue(refreshed.Message);
        refreshed.Data!.RefreshTokenExpiresAt.Should().Be(endsAt);
        refreshed.Data.User.Impersonation!.EndsAt.Should().Be(endsAt);
        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(refreshed.Data.AccessToken);
        jwt.GetClaim(MmfClaimTypes.ImpersonatorId).Value.Should().Be(luis.UserId.ToString());

        _host.Db.Clock.UtcNow = endsAt;
        (await Run(new FakeCurrentUser(), s => s.Auth.RefreshPortalAsync(refreshed.Data.RefreshToken, default)))
            .ErrorCode.Should().Be(AuthErrorCodes.SessionEnded);
    }

    [Fact]
    public async Task Refresh_ends_the_session_when_the_staff_user_loses_the_right_to_impersonate()
    {
        var (luis, _, session) = await ImpersonateMayaAsync();
        await _host.Query(db => db.AppUsers.Where(u => u.Id == luis.UserId).ExecuteUpdateAsync(u => u.SetProperty(x => x.IsActive, false)));

        (await Run(new FakeCurrentUser(), s => s.Auth.RefreshPortalAsync(session.RefreshToken, default)))
            .ErrorCode.Should().Be(AuthErrorCodes.SessionEnded);
    }

    [Fact]
    public async Task Me_shows_who_is_impersonating_and_until_when()
    {
        var (_, _, session) = await ImpersonateMayaAsync();

        var me = await Run(FakeCurrentUser.FromAccessToken(session.AccessToken), s => s.Auth.GetPortalMeAsync(default));

        me.Success.Should().BeTrue(me.Message);
        me.Data!.Impersonation.Should().Be(session.User.Impersonation);
    }

    [Fact]
    public async Task Claim_withdraw_change_selection_and_change_password_are_refused_while_impersonating()
    {
        var (_, _, session) = await ImpersonateMayaAsync();
        var caller = FakeCurrentUser.FromAccessToken(session.AccessToken);
        var withdraw = new WithdrawRequest("ChangedPlans");
        var change = new ChangeSelectionRequest("ChangedPlans", "any");

        async Task<string?> ClaimCall(Func<Services, Task<ServiceResult<ClaimDto>>> call) => (await Run(caller, call)).ErrorCode;
        (await ClaimCall(s => ClaimServices.Claims(s.Context, caller, _host.Db.Clock, _host.Db.AuditContext).SubmitAsync("DA-2027-000123", default)))
            .Should().Be(ErrorCodes.ImpersonationNotAllowed);
        (await ClaimCall(s => ClaimServices.Claims(s.Context, caller, _host.Db.Clock, _host.Db.AuditContext).WithdrawAsync("DA-2027-000123", withdraw, default)))
            .Should().Be(ErrorCodes.ImpersonationNotAllowed);
        (await ClaimCall(s => ClaimServices.Claims(s.Context, caller, _host.Db.Clock, _host.Db.AuditContext).ChangeSelectionAsync("DA-2027-000123", change, default)))
            .Should().Be(ErrorCodes.ImpersonationNotAllowed);

        var password = await Run(caller, s => s.Account.ChangePasswordAsync(
            new ChangePasswordRequest { CurrentPassword = "whatever-1", NewPassword = "Another-password-2" }, default));
        password.ErrorCode.Should().Be(ErrorCodes.ImpersonationNotAllowed);
    }

    [Fact]
    public async Task Changes_made_while_impersonating_are_stamped_and_audited_as_the_staff_user()
    {
        var (luis, maya, session) = await ImpersonateMayaAsync();
        var account = await AccountOfAsync(maya);
        _host.Db.CurrentUser = FakeCurrentUser.FromAccessToken(session.AccessToken);

        await using (var context = _host.Db.NewContext())
        {
            var student = await context.Students.SingleAsync(s => s.Id == maya);
            student.PreferredName = "Mae";
            await context.SaveChangesAsync();
        }

        (await _host.Query(db => db.Students.Where(s => s.Id == maya).Select(s => s.UpdatedById).SingleAsync())).Should().Be(luis.UserId);
        var audit = await _host.Query(db => db.AuditLogs.SingleAsync(a => a.EntityId == maya && a.FieldName == "PreferredName"));
        audit.ActorType.Should().Be(ActorType.Staff);
        audit.ActorId.Should().Be($"staff:{luis.UserName}");
        audit.ActorUserId.Should().Be(luis.UserId);
        audit.ImpersonatedUserId.Should().Be(account);
    }

    [Fact]
    public async Task Signing_out_of_the_console_ends_the_staff_users_impersonation_sessions()
    {
        var (luis, _, session) = await ImpersonateMayaAsync();

        (await Run(luis, s => s.Auth.SignOutAsync(null, default))).Success.Should().BeTrue();

        (await Run(new FakeCurrentUser(), s => s.Auth.RefreshPortalAsync(session.RefreshToken, default)))
            .ErrorCode.Should().Be(AuthErrorCodes.SessionEnded);
    }
}
