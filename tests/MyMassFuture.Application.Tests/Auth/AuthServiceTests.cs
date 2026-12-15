using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using MyMassFuture.Application.Common;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Auth;
using MyMassFuture.Shared.Enums;
using MyMassFuture.TestSupport;

namespace MyMassFuture.Application.Tests.Auth;

/// <summary>Sign-in, lockout, refresh rotation and "who am I" (MASTER_PLAN.md sections 5.1 to 5.4).</summary>
public sealed class AuthServiceTests : IDisposable
{
    private readonly AuthTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private static LoginRequest Login(string login, string password = AccountSeeder.Password) => new() { UserNameOrEmail = login, Password = password };

    [Fact]
    public async Task Portal_sign_in_issues_a_session_and_records_it()
    {
        var user = await _host.SeedAsync(s => s.AddUser("Maya.Santos@Example.org", RoleConstants.Student));

        using var scope = _host.NewScope();
        var result = await scope.Auth.SignInPortalAsync(Login("  MAYA.SANTOS@example.org "), default);

        result.Success.Should().BeTrue();
        var session = result.Data!;
        session.App.Should().Be(AppNames.Portal);
        session.User.Roles.Should().Equal(RoleConstants.Student);
        session.User.Student!.LinkStatus.Should().Be(LinkStatus.NotLinked);
        session.AccessTokenExpiresAt.Should().Be(_host.Clock.UtcNow.AddMinutes(30));
        session.RefreshTokenExpiresAt.Should().Be(_host.Clock.UtcNow.AddDays(7));

        using var check = _host.NewScope();
        var stored = await check.Context.RefreshTokens.SingleAsync();
        stored.TokenHash.Should().Be(SecureToken.Hash(session.RefreshToken)).And.NotBe(session.RefreshToken);
        stored.App.Should().Be(AppNames.Portal);
        (await check.Context.AppUsers.SingleAsync(u => u.Id == user.Id)).LastLoginAt.Should().Be(_host.Clock.UtcNow);

        var audit = await check.Context.AuditLogs.SingleAsync(a => a.Action == "Auth.SignedIn");
        audit.ActorType.Should().Be(ActorType.Student);
        audit.ActorUserId.Should().Be(user.Id);
        audit.ActorId.Should().Be($"student:{user.Id}");
    }

    [Fact]
    public async Task Sign_in_accepts_the_username_in_any_case_instead_of_the_email()
    {
        var user = await _host.SeedAsync(s => s.AddUser("luis.ortega@example.org", RoleConstants.OperationsAnalyst));

        using var scope = _host.NewScope();
        var result = await scope.Auth.SignInConsoleAsync(Login(" Luis.Ortega "), default);

        result.Success.Should().BeTrue(result.Message);
        result.Data!.User.UserId.Should().Be(user.Id);
    }

    [Fact]
    public async Task Wrong_password_by_username_counts_toward_the_lockout_like_one_by_email()
    {
        var user = await _host.SeedAsync(s => s.AddUser("luis.ortega@example.org", RoleConstants.OperationsAnalyst));

        using (var scope = _host.NewScope())
        {
            (await scope.Auth.SignInConsoleAsync(Login("luis.ortega", "wrong-password-1"), default)).ErrorCode.Should().Be(AuthErrorCodes.InvalidCredentials);
            (await scope.Auth.SignInConsoleAsync(Login("unknown.user", "wrong-password-1"), default)).ErrorCode.Should().Be(AuthErrorCodes.InvalidCredentials);
        }

        using var check = _host.NewScope();
        (await check.Context.AppUsers.SingleAsync(u => u.Id == user.Id)).FailedLoginCount.Should().Be(1);
    }

    [Fact]
    public async Task Access_token_carries_roles_app_session_and_scope()
    {
        var (user, student) = await _host.SeedAsync(s =>
        {
            var u = s.AddUser("maya.santos@example.org", RoleConstants.Student);
            return (u, s.AddStudent(u, LinkStatus.LinkedByVerification));
        });

        using var scope = _host.NewScope();
        var session = (await scope.Auth.SignInPortalAsync(Login("maya.santos@example.org"), default)).Data!;

        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(session.AccessToken);
        string Claim(string type) => jwt.Claims.Single(c => c.Type == type).Value;
        Claim(MmfClaimTypes.Subject).Should().Be(user.Id.ToString());
        Claim(MmfClaimTypes.App).Should().Be(AppNames.Portal);
        Claim(MmfClaimTypes.Role).Should().Be(RoleConstants.Student);
        Claim(MmfClaimTypes.StudentId).Should().Be(student.Id.ToString());
        Guid.TryParse(Claim(MmfClaimTypes.SessionId), out _).Should().BeTrue();
        jwt.Claims.Should().NotContain(c => c.Type == MmfClaimTypes.GuardianId || c.Type == MmfClaimTypes.InstitutionId);
    }

    [Fact]
    public async Task Institution_user_token_carries_the_institution()
    {
        var institution = await _host.SeedAsync(s =>
        {
            var college = s.AddInstitution();
            s.AddUser("dana.kim@example.org", RoleConstants.InstitutionUser, institutionId: college.Id);
            return college;
        });

        using var scope = _host.NewScope();
        var session = (await scope.Auth.SignInConsoleAsync(Login("dana.kim@example.org"), default)).Data!;

        new JsonWebTokenHandler().ReadJsonWebToken(session.AccessToken).Claims
            .Single(c => c.Type == MmfClaimTypes.InstitutionId).Value.Should().Be(institution.Id.ToString());
        session.User.Institution!.Code.Should().Be("SSU");
        session.User.Institution.Segment.Should().Be(InstitutionSegment.StateUniversity);
        session.User.Environment.Should().Be("Development");
        session.RefreshTokenExpiresAt.Should().Be(_host.Clock.UtcNow.AddHours(12));
    }

    [Fact]
    public async Task Unknown_email_and_wrong_password_get_the_same_answer()
    {
        await _host.SeedAsync(s => s.AddUser("erin.walsh@example.org", RoleConstants.ProgramAdministrator));

        using var scope = _host.NewScope();
        var unknown = await scope.Auth.SignInConsoleAsync(Login("nobody@example.org"), default);
        var wrong = await scope.Auth.SignInConsoleAsync(Login("erin.walsh@example.org", "Wrong-password-1"), default);

        unknown.ErrorCode.Should().Be(AuthErrorCodes.InvalidCredentials);
        wrong.ErrorCode.Should().Be(AuthErrorCodes.InvalidCredentials);
        wrong.Message.Should().Be(unknown.Message);
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_sign_in_for_fifteen_minutes()
    {
        var user = await _host.SeedAsync(s => s.AddUser("luis.ortega@example.org", RoleConstants.OperationsAnalyst));

        for (var i = 1; i <= 4; i++)
        {
            using var attempt = _host.NewScope();
            (await attempt.Auth.SignInConsoleAsync(Login("luis.ortega@example.org", "Wrong-password-1"), default))
                .ErrorCode.Should().Be(AuthErrorCodes.InvalidCredentials);
        }

        using (var fifth = _host.NewScope())
        {
            (await fifth.Auth.SignInConsoleAsync(Login("luis.ortega@example.org", "Wrong-password-1"), default))
                .ErrorCode.Should().Be(AuthErrorCodes.LockedOut);
        }

        using (var rightPasswordWhileLocked = _host.NewScope())
        {
            var locked = await rightPasswordWhileLocked.Auth.SignInConsoleAsync(Login("luis.ortega@example.org"), default);
            locked.ErrorCode.Should().Be(AuthErrorCodes.LockedOut);
            locked.Message.Should().Contain("15 minutes");
        }

        using (var check = _host.NewScope())
        {
            (await check.Context.AppUsers.SingleAsync(u => u.Id == user.Id)).LockoutEndAt.Should().Be(_host.Clock.UtcNow.AddMinutes(15));
            (await check.Context.AuditLogs.CountAsync(a => a.Action == "Auth.LockedOut")).Should().Be(1);
        }

        _host.Clock.Advance(TimeSpan.FromMinutes(15));
        using var afterLockout = _host.NewScope();
        (await afterLockout.Auth.SignInConsoleAsync(Login("luis.ortega@example.org"), default)).Success.Should().BeTrue();

        using var final = _host.NewScope();
        var reset = await final.Context.AppUsers.SingleAsync(u => u.Id == user.Id);
        reset.FailedLoginCount.Should().Be(0);
        reset.LockoutEndAt.Should().BeNull();
    }

    [Fact]
    public async Task Each_app_accepts_only_its_own_accounts()
    {
        await _host.SeedAsync(s =>
        {
            s.AddUser("maya.santos@example.org", RoleConstants.Student);
            return s.AddUser("erin.walsh@example.org", RoleConstants.ProgramAdministrator);
        });

        using var scope = _host.NewScope();
        (await scope.Auth.SignInConsoleAsync(Login("maya.santos@example.org"), default)).ErrorCode.Should().Be(AuthErrorCodes.InvalidCredentials);
        (await scope.Auth.SignInPortalAsync(Login("erin.walsh@example.org"), default)).ErrorCode.Should().Be(AuthErrorCodes.InvalidCredentials);

        // A right password on the wrong app does not count toward the lockout.
        using var check = _host.NewScope();
        (await check.Context.AppUsers.Select(u => u.FailedLoginCount).ToListAsync()).Should().AllBeEquivalentTo(0);
    }

    [Fact]
    public async Task Unverified_portal_account_is_asked_to_confirm_its_email()
    {
        await _host.SeedAsync(s => s.AddUser("jordan.pierre@example.org", RoleConstants.Student, emailVerified: false));

        using var scope = _host.NewScope();
        (await scope.Auth.SignInPortalAsync(Login("jordan.pierre@example.org"), default)).ErrorCode.Should().Be(AuthErrorCodes.EmailNotVerified);
    }

    [Fact]
    public async Task Inactive_account_cannot_sign_in()
    {
        await _host.SeedAsync(s => s.AddUser("former@example.org", RoleConstants.OperationsAnalyst, isActive: false));

        using var scope = _host.NewScope();
        (await scope.Auth.SignInConsoleAsync(Login("former@example.org"), default)).ErrorCode.Should().Be(AuthErrorCodes.InvalidCredentials);
    }

    [Fact]
    public async Task Refresh_rotates_the_token_and_keeps_the_session()
    {
        await _host.SeedAsync(s => s.AddUser("maya.santos@example.org", RoleConstants.Student));
        var first = await SignInPortalAsync("maya.santos@example.org");

        _host.Clock.Advance(TimeSpan.FromMinutes(10));
        using var scope = _host.NewScope();
        var refreshed = await scope.Auth.RefreshPortalAsync(first.RefreshToken, default);

        refreshed.Success.Should().BeTrue();
        refreshed.Data!.RefreshToken.Should().NotBe(first.RefreshToken);

        using var check = _host.NewScope();
        var tokens = await check.Context.RefreshTokens.ToListAsync();
        tokens.Should().HaveCount(2).And.OnlyContain(t => t.SessionId == tokens[0].SessionId);
        var old = tokens.Single(t => t.TokenHash == SecureToken.Hash(first.RefreshToken));
        old.RevokedAt.Should().Be(_host.Clock.UtcNow);
        old.ReplacedByTokenHash.Should().Be(SecureToken.Hash(refreshed.Data.RefreshToken));
    }

    [Fact]
    public async Task Retired_token_works_in_the_grace_period_then_reuse_revokes_the_session()
    {
        await _host.SeedAsync(s => s.AddUser("maya.santos@example.org", RoleConstants.Student));
        var first = await SignInPortalAsync("maya.santos@example.org");

        using (var rotate = _host.NewScope())
        {
            (await rotate.Auth.RefreshPortalAsync(first.RefreshToken, default)).Success.Should().BeTrue();
        }

        _host.Clock.Advance(TimeSpan.FromSeconds(30));
        using (var secondTab = _host.NewScope())
        {
            (await secondTab.Auth.RefreshPortalAsync(first.RefreshToken, default)).Success.Should().BeTrue("a second tab refreshed at the same time");
        }

        _host.Clock.Advance(TimeSpan.FromSeconds(60));
        using (var replay = _host.NewScope())
        {
            var reused = await replay.Auth.RefreshPortalAsync(first.RefreshToken, default);
            reused.Kind.Should().Be(ServiceResultKind.Unauthorized);
            reused.ErrorCode.Should().Be(AuthErrorCodes.SessionEnded);
        }

        using var check = _host.NewScope();
        (await check.Context.RefreshTokens.AllAsync(t => t.RevokedAt != null)).Should().BeTrue("reuse ends the whole session");
        (await check.Context.AuditLogs.AnyAsync(a => a.Action == "Auth.RefreshTokenReused")).Should().BeTrue();
    }

    [Fact]
    public async Task Refresh_fails_for_a_missing_unknown_expired_or_other_app_token()
    {
        await _host.SeedAsync(s => s.AddUser("maya.santos@example.org", RoleConstants.Student));
        var session = await SignInPortalAsync("maya.santos@example.org");

        using (var scope = _host.NewScope())
        {
            (await scope.Auth.RefreshPortalAsync(null, default)).Kind.Should().Be(ServiceResultKind.Unauthorized);
            (await scope.Auth.RefreshPortalAsync("not-a-real-token", default)).Kind.Should().Be(ServiceResultKind.Unauthorized);
            (await scope.Auth.RefreshConsoleAsync(session.RefreshToken, default)).Kind.Should().Be(ServiceResultKind.Unauthorized);
        }

        _host.Clock.Advance(TimeSpan.FromDays(7));
        using var expired = _host.NewScope();
        (await expired.Auth.RefreshPortalAsync(session.RefreshToken, default)).Kind.Should().Be(ServiceResultKind.Unauthorized);
    }

    [Fact]
    public async Task Refresh_stops_working_when_the_account_is_deactivated()
    {
        var user = await _host.SeedAsync(s => s.AddUser("luis.ortega@example.org", RoleConstants.OperationsAnalyst));
        LoginRequest login = Login("luis.ortega@example.org");
        string refreshToken;
        using (var signIn = _host.NewScope())
        {
            refreshToken = (await signIn.Auth.SignInConsoleAsync(login, default)).Data!.RefreshToken;
        }

        using (var deactivate = _host.NewScope())
        {
            (await deactivate.Context.AppUsers.SingleAsync(u => u.Id == user.Id)).IsActive = false;
            await deactivate.Context.SaveChangesAsync();
        }

        using var scope = _host.NewScope();
        (await scope.Auth.RefreshConsoleAsync(refreshToken, default)).Kind.Should().Be(ServiceResultKind.Unauthorized);
    }

    [Fact]
    public async Task Sign_out_revokes_the_session()
    {
        await _host.SeedAsync(s => s.AddUser("maya.santos@example.org", RoleConstants.Student));
        var session = await SignInPortalAsync("maya.santos@example.org");

        _host.SignInAs(session);
        using (var scope = _host.NewScope())
        {
            (await scope.Auth.SignOutAsync(session.RefreshToken, default)).Success.Should().BeTrue();
        }

        _host.CurrentUser = new();
        using var after = _host.NewScope();
        (await after.Auth.RefreshPortalAsync(session.RefreshToken, default)).Kind.Should().Be(ServiceResultKind.Unauthorized);
        (await after.Context.AuditLogs.AnyAsync(a => a.Action == "Auth.SignedOut")).Should().BeTrue();
    }

    [Fact]
    public async Task Me_shows_a_linked_student_record()
    {
        await _host.SeedAsync(s =>
        {
            var user = s.AddUser("maya.santos@example.org", RoleConstants.Student);
            return s.AddStudent(user, LinkStatus.LinkedByVerification, new DateOnly(2009, 6, 2));
        });
        _host.SignInAs(await SignInPortalAsync("maya.santos@example.org"));

        using var scope = _host.NewScope();
        var me = (await scope.Auth.GetPortalMeAsync(default)).Data!;

        me.Student!.StudentId.Should().NotBeNull();
        me.Student.LinkStatus.Should().Be(LinkStatus.LinkedByVerification);
        me.Student.IsUnder18.Should().BeTrue("Maya turns 18 on 2027-06-02 and today is 2027-03-14");
        me.Student.PreferredName.Should().Be("Maya");
        me.EmailVerified.Should().BeTrue();
        me.IsPreview.Should().BeFalse();
    }

    [Fact]
    public async Task Me_shows_Locked_before_linking_when_the_account_locked_its_record()
    {
        await _host.SeedAsync(s =>
        {
            var user = s.AddUser("lin.chen@example.org", RoleConstants.Student);
            var record = s.AddStudent(null, LinkStatus.Locked, sasid: "1034567890");
            return s.Context.LinkAttempts.Add(new LinkAttempt
            {
                UserId = user.Id,
                CandidateStudentId = record.Id,
                Step = LinkStep.VerifyIdentity,
                Result = LinkResult.Locked,
                FailedSetCount = 3,
            }).Entity;
        });
        _host.SignInAs(await SignInPortalAsync("lin.chen@example.org"));

        using var me = _host.NewScope();
        var student = (await me.Auth.GetPortalMeAsync(default)).Data!.Student!;
        student.StudentId.Should().BeNull();
        student.LinkStatus.Should().Be(LinkStatus.Locked);
    }

    [Fact]
    public async Task Me_lists_a_guardians_active_students_only()
    {
        await _host.SeedAsync(s =>
        {
            var guardianUser = s.AddUser("ana.santos@example.org", RoleConstants.Guardian);
            var maya = s.AddStudent(null, LinkStatus.LinkedByVerification);
            var other = s.AddStudent(null, LinkStatus.LinkedByVerification, sasid: "1099999999");
            var guardian = s.Context.Guardians.Add(new Guardian { FirstName = "Ana", LastName = "Santos", Email = "ana.santos@example.org", User = guardianUser }).Entity;
            s.Context.GuardianAccesses.AddRange(
                new GuardianAccess { Student = maya, Guardian = guardian, InviteEmail = guardian.Email, RelationshipCode = "PARENT", Status = GuardianAccessStatus.Active, InviteTokenHash = SecureToken.Hash("a") },
                new GuardianAccess { Student = other, Guardian = guardian, InviteEmail = guardian.Email, RelationshipCode = "PARENT", Status = GuardianAccessStatus.Revoked, InviteTokenHash = SecureToken.Hash("b") });
            return guardian;
        });

        var session = await SignInPortalAsync("ana.santos@example.org");
        session.User.Guardian!.Students.Should().ContainSingle().Which.DisplayName.Should().Be("Maya Santos");
        new JsonWebTokenHandler().ReadJsonWebToken(session.AccessToken).Claims
            .Single(c => c.Type == MmfClaimTypes.GuardianId).Value.Should().Be(session.User.Guardian.GuardianId.ToString());
    }

    [Fact]
    public async Task Console_me_reports_a_forced_password_change()
    {
        await _host.SeedAsync(s => s.AddUser("new.analyst@example.org", RoleConstants.OperationsAnalyst, mustChangePassword: true));
        using var signIn = _host.NewScope();
        var session = (await signIn.Auth.SignInConsoleAsync(Login("new.analyst@example.org"), default)).Data!;
        _host.SignInAs(session);

        using var scope = _host.NewScope();
        var me = (await scope.Auth.GetConsoleMeAsync(default)).Data!;
        me.MustChangePassword.Should().BeTrue();
        me.Institution.Should().BeNull();
        me.DemoEnabled.Should().BeTrue();
    }

    [Fact]
    public async Task Linked_student_check_follows_the_record_status_and_owner()
    {
        var (maya, mayaRecord, otherRecord) = await _host.SeedAsync(s =>
        {
            var user = s.AddUser("maya.santos@example.org", RoleConstants.Student);
            return (user, s.AddStudent(user, LinkStatus.LinkedByDhe), s.AddStudent(null, LinkStatus.LinkedByVerification, sasid: "1099999999"));
        });

        _host.CurrentUser = AuthCaller(maya.Id, mayaRecord.Id);
        using (var linked = _host.NewScope())
        {
            (await linked.Auth.IsCurrentStudentLinkedAsync(default)).Should().BeTrue();
        }

        _host.CurrentUser = AuthCaller(maya.Id, otherRecord.Id);
        using (var notTheirs = _host.NewScope())
        {
            (await notTheirs.Auth.IsCurrentStudentLinkedAsync(default)).Should().BeFalse("the record belongs to no account");
        }

        using (var lockRecord = _host.NewScope())
        {
            (await lockRecord.Context.Students.SingleAsync(s => s.Id == mayaRecord.Id)).LinkStatus = LinkStatus.Locked;
            await lockRecord.Context.SaveChangesAsync();
        }

        _host.CurrentUser = AuthCaller(maya.Id, mayaRecord.Id);
        using var locked = _host.NewScope();
        (await locked.Auth.IsCurrentStudentLinkedAsync(default)).Should().BeFalse();
    }

    private async Task<Application.Models.Auth.AuthSession<MeDto>> SignInPortalAsync(string email)
    {
        using var scope = _host.NewScope();
        var result = await scope.Auth.SignInPortalAsync(Login(email), default);
        result.Success.Should().BeTrue(result.Message);
        return result.Data!;
    }

    private static Fakes.FakeCurrentUser AuthCaller(Guid userId, Guid studentId) => new()
    {
        IsAuthenticated = true,
        UserId = userId,
        Roles = [RoleConstants.Student],
        App = AppNames.Portal,
        StudentId = studentId,
        ActorType = ActorType.Student,
    };
}
