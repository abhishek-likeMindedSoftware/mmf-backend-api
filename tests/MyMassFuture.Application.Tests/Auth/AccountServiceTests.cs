using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Common;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Auth;
using MyMassFuture.Shared.Enums;
using MyMassFuture.TestSupport;

namespace MyMassFuture.Application.Tests.Auth;

/// <summary>Registration, email verification, forgot, reset and change password (MASTER_PLAN.md section 5.1).</summary>
public sealed class AccountServiceTests : IDisposable
{
    private const string NewPassword = "Brand-new-pass-7";

    private readonly AuthTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Register_creates_an_unverified_student_and_emails_a_verification_link()
    {
        await _host.SeedAsync(_ => 0);

        using var scope = _host.NewScope();
        var result = await scope.Account.RegisterStudentAsync(StudentRequest(" Jordan.Pierre@Example.org", NewPassword, userName: " Jordan.P ", phoneNumber: " 617-555-0100 "), default);

        result.Success.Should().BeTrue();
        result.Data!.EmailVerificationRequired.Should().BeTrue();

        using var check = _host.NewScope();
        var user = await check.Context.AppUsers.Include(u => u.UserRoles).ThenInclude(r => r.Role).SingleAsync();
        user.Email.Should().Be("jordan.pierre@example.org");
        user.UserName.Should().Be("jordan.p");
        user.FirstName.Should().Be("Jordan");
        user.LastName.Should().Be("Pierre");
        user.DisplayName.Should().Be("Jordan Pierre");
        user.PhoneNumber.Should().Be("617-555-0100");
        user.EmailVerifiedAt.Should().BeNull();
        user.PasswordHash.Should().NotContain(NewPassword);
        user.UserRoles.Select(r => r.Role.Name).Should().Equal(RoleConstants.Student);

        var mail = _host.Email.Sent.Should().ContainSingle().Subject;
        mail.To.Should().Be("jordan.pierre@example.org");
        mail.HtmlBody.Should().Contain($"{AuthTestHost.PortalUrl}/verify-email?token=");
        var stored = await check.Context.AuthTokens.SingleAsync();
        stored.Purpose.Should().Be(AuthTokenPurpose.EmailVerification);
        stored.TokenHash.Should().Be(SecureToken.Hash(_host.Email.LastToken()));
        stored.ExpiresAt.Should().Be(_host.Clock.UtcNow.AddHours(24));

        var created = await check.Context.AuditLogs.SingleAsync(a => a.Action == "AppUser.Created");
        created.ActorType.Should().Be(ActorType.Student);
        created.ActorUserId.Should().Be(user.Id);
        user.CreatedById.Should().Be(user.Id);
    }

    [Theory]
    [InlineData("short1A")]
    [InlineData("nodigitsatall")]
    [InlineData("1234567890123")]
    [InlineData("new.student@example.org1")]
    public async Task Register_rejects_a_weak_password(string password)
    {
        await _host.SeedAsync(_ => 0);
        var email = password.Contains('@') ? password : "new.student@example.org";

        using var scope = _host.NewScope();
        var result = await scope.Account.RegisterStudentAsync(StudentRequest(email, password), default);

        result.ErrorCode.Should().Be(AuthErrorCodes.WeakPassword);
        _host.Email.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Register_rejects_an_email_already_in_use_whatever_its_case()
    {
        await _host.SeedAsync(s => s.AddUser("maya.santos@example.org", RoleConstants.Student));

        using var scope = _host.NewScope();
        var result = await scope.Account.RegisterStudentAsync(StudentRequest("MAYA.SANTOS@example.org", NewPassword), default);

        result.Kind.Should().Be(ServiceResultKind.Conflict);
        result.ErrorCode.Should().Be(AuthErrorCodes.EmailTaken);
    }

    [Fact]
    public async Task Register_rejects_a_username_already_in_use_whatever_its_case()
    {
        await _host.SeedAsync(s => s.AddUser("maya.santos@example.org", RoleConstants.Student));

        using var scope = _host.NewScope();
        var result = await scope.Account.RegisterStudentAsync(StudentRequest("someone.new@example.org", NewPassword, userName: "Maya.Santos"), default);

        result.Kind.Should().Be(ServiceResultKind.Conflict);
        result.ErrorCode.Should().Be(AuthErrorCodes.UserNameTaken);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("has@sign")]
    [InlineData(".starts-with-dot")]
    [InlineData("has space")]
    public async Task Register_rejects_a_username_that_breaks_the_rule(string userName)
    {
        await _host.SeedAsync(_ => 0);

        using var scope = _host.NewScope();
        var result = await scope.Account.RegisterStudentAsync(StudentRequest("new.student@example.org", NewPassword, userName: userName), default);

        result.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        result.Errors.Should().ContainKey("userName");
    }

    [Fact]
    public async Task Register_rejects_a_password_equal_to_the_username()
    {
        await _host.SeedAsync(_ => 0);

        using var scope = _host.NewScope();
        var result = await scope.Account.RegisterStudentAsync(StudentRequest("new.student@example.org", "student2027", userName: "Student2027"), default);

        result.ErrorCode.Should().Be(AuthErrorCodes.WeakPassword);
    }

    [Fact]
    public async Task Register_without_a_published_template_fails_and_creates_nothing()
    {
        await _host.SeedAsync(s => s.Context.EmailTemplates.ExecuteDelete());

        using var scope = _host.NewScope();
        var act = () => scope.Account.RegisterStudentAsync(StudentRequest("new.student@example.org", NewPassword), default);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*verify_email*");
        using var check = _host.NewScope();
        (await check.Context.AppUsers.AnyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task Verification_link_works_once_then_the_student_can_sign_in()
    {
        await _host.SeedAsync(_ => 0);
        using (var register = _host.NewScope())
        {
            await register.Account.RegisterStudentAsync(StudentRequest("new.student@example.org", NewPassword), default);
        }

        var token = _host.Email.LastToken();
        using (var verify = _host.NewScope())
        {
            (await verify.Account.VerifyEmailAsync(new VerifyEmailRequest { Token = token }, default)).Data!.Verified.Should().BeTrue();
        }

        using (var again = _host.NewScope())
        {
            (await again.Account.VerifyEmailAsync(new VerifyEmailRequest { Token = token }, default)).ErrorCode.Should().Be(AuthErrorCodes.TokenInvalid);
        }

        using var signIn = _host.NewScope();
        (await signIn.Auth.SignInPortalAsync(new LoginRequest { UserNameOrEmail = "new.student@example.org", Password = NewPassword }, default)).Success.Should().BeTrue();
    }

    [Fact]
    public async Task Verification_link_expires_after_24_hours()
    {
        await _host.SeedAsync(_ => 0);
        using (var register = _host.NewScope())
        {
            await register.Account.RegisterStudentAsync(StudentRequest("new.student@example.org", NewPassword), default);
        }

        _host.Clock.Advance(TimeSpan.FromHours(24));
        using var verify = _host.NewScope();
        (await verify.Account.VerifyEmailAsync(new VerifyEmailRequest { Token = _host.Email.LastToken() }, default))
            .ErrorCode.Should().Be(AuthErrorCodes.TokenInvalid);
    }

    [Fact]
    public async Task Forgot_password_answers_the_same_for_an_unknown_email_and_sends_nothing()
    {
        await _host.SeedAsync(_ => 0);

        using var scope = _host.NewScope();
        var result = await scope.Account.ForgotPasswordAsync(new ForgotPasswordRequest { Email = "nobody@example.org" }, default);

        result.Success.Should().BeTrue();
        _host.Email.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Staff_reset_link_opens_the_console_and_reset_ends_every_session()
    {
        await _host.SeedAsync(s => s.AddUser("luis.ortega@example.org", RoleConstants.OperationsAnalyst, mustChangePassword: true));
        string oldRefresh;
        using (var signIn = _host.NewScope())
        {
            oldRefresh = (await signIn.Auth.SignInConsoleAsync(new LoginRequest { UserNameOrEmail = "luis.ortega@example.org", Password = AccountSeeder.Password }, default)).Data!.RefreshToken;
        }

        using (var forgot = _host.NewScope())
        {
            (await forgot.Account.ForgotPasswordAsync(new ForgotPasswordRequest { Email = "luis.ortega@example.org" }, default)).Success.Should().BeTrue();
        }

        _host.Email.Sent.Single().HtmlBody.Should().Contain($"{AuthTestHost.ConsoleUrl}/reset-password?token=");
        var token = _host.Email.LastToken();

        using (var weak = _host.NewScope())
        {
            (await weak.Account.ResetPasswordAsync(new ResetPasswordRequest { Token = token, NewPassword = "weak" }, default))
                .ErrorCode.Should().Be(AuthErrorCodes.WeakPassword);
        }

        using (var reset = _host.NewScope())
        {
            (await reset.Account.ResetPasswordAsync(new ResetPasswordRequest { Token = token, NewPassword = NewPassword }, default)).Success.Should().BeTrue();
        }

        using (var reuse = _host.NewScope())
        {
            (await reuse.Account.ResetPasswordAsync(new ResetPasswordRequest { Token = token, NewPassword = NewPassword }, default))
                .ErrorCode.Should().Be(AuthErrorCodes.TokenInvalid);
        }

        using var check = _host.NewScope();
        (await check.Auth.RefreshConsoleAsync(oldRefresh, default)).Kind.Should().Be(ServiceResultKind.Unauthorized);
        var signedIn = await check.Auth.SignInConsoleAsync(new LoginRequest { UserNameOrEmail = "luis.ortega@example.org", Password = NewPassword }, default);
        signedIn.Data!.User.MustChangePassword.Should().BeFalse();
    }

    [Fact]
    public async Task Reset_password_unlocks_a_locked_account()
    {
        await _host.SeedAsync(s =>
        {
            var user = s.AddUser("maya.santos@example.org", RoleConstants.Student);
            user.LockoutEndAt = new DateTime(2027, 3, 14, 16, 0, 0, DateTimeKind.Utc);
            return user;
        });

        using (var forgot = _host.NewScope())
        {
            await forgot.Account.ForgotPasswordAsync(new ForgotPasswordRequest { Email = "maya.santos@example.org" }, default);
        }

        using (var reset = _host.NewScope())
        {
            await reset.Account.ResetPasswordAsync(new ResetPasswordRequest { Token = _host.Email.LastToken(), NewPassword = NewPassword }, default);
        }

        using var signIn = _host.NewScope();
        (await signIn.Auth.SignInPortalAsync(new LoginRequest { UserNameOrEmail = "maya.santos@example.org", Password = NewPassword }, default)).Success.Should().BeTrue();
    }

    [Fact]
    public async Task Change_password_checks_the_current_one_and_refuses_weak_or_unchanged_passwords()
    {
        await _host.SeedAsync(s => s.AddUser("erin.walsh@example.org", RoleConstants.ProgramAdministrator));
        await SignInConsoleAsync("erin.walsh@example.org");

        using var scope = _host.NewScope();
        (await scope.Account.ChangePasswordAsync(new ChangePasswordRequest { CurrentPassword = "Wrong-password-1", NewPassword = NewPassword }, default))
            .ErrorCode.Should().Be(AuthErrorCodes.InvalidCredentials);
        (await scope.Account.ChangePasswordAsync(new ChangePasswordRequest { CurrentPassword = AccountSeeder.Password, NewPassword = "weak" }, default))
            .ErrorCode.Should().Be(AuthErrorCodes.WeakPassword);
        (await scope.Account.ChangePasswordAsync(new ChangePasswordRequest { CurrentPassword = AccountSeeder.Password, NewPassword = AccountSeeder.Password }, default))
            .ErrorCode.Should().Be(AuthErrorCodes.PasswordReused);
    }

    [Fact]
    public async Task Change_password_clears_the_forced_change_and_signs_out_other_devices_only()
    {
        await _host.SeedAsync(s => s.AddUser("new.analyst@example.org", RoleConstants.OperationsAnalyst, mustChangePassword: true));
        var otherDevice = await SignInConsoleAsync("new.analyst@example.org");
        var thisDevice = await SignInConsoleAsync("new.analyst@example.org");

        using (var scope = _host.NewScope())
        {
            var result = await scope.Account.ChangePasswordAsync(new ChangePasswordRequest { CurrentPassword = AccountSeeder.Password, NewPassword = NewPassword }, default);
            result.Data.Should().BeOfType<ConsoleMeDto>().Which.MustChangePassword.Should().BeFalse();
        }

        _host.CurrentUser = new();
        using var check = _host.NewScope();
        (await check.Auth.RefreshConsoleAsync(otherDevice.RefreshToken, default)).Kind.Should().Be(ServiceResultKind.Unauthorized);
        (await check.Auth.RefreshConsoleAsync(thisDevice.RefreshToken, default)).Success.Should().BeTrue();
        (await check.Context.AuditLogs.AnyAsync(a => a.Action == "Auth.PasswordChanged")).Should().BeTrue();
    }

    [Fact]
    public async Task Guardian_registers_from_an_invite_and_is_signed_in()
    {
        const string invite = "invite-token-for-ana";
        await SeedInviteAsync(invite, "ana.santos@example.org", _host.Clock.UtcNow.AddDays(14), "1012345678");

        using var scope = _host.NewScope();
        var result = await scope.Account.RegisterGuardianAsync(GuardianRequest(invite, "Ana.Santos@example.org"), default);

        result.Success.Should().BeTrue(result.Message);
        var me = result.Data!.User;
        me.Roles.Should().Equal(RoleConstants.Guardian);
        using (var account = _host.NewScope())
        {
            var user = await account.Context.AppUsers.SingleAsync(u => u.Id == me.UserId);
            user.UserName.Should().Be("ana.s");
            user.PhoneNumber.Should().Be("508-555-0142");
            (await account.Context.Guardians.SingleAsync()).MobilePhone.Should().Be("508-555-0142");
        }

        me.EmailVerified.Should().BeTrue();
        me.DisplayName.Should().Be("Ana Santos");
        me.Guardian!.Students.Should().BeEmpty("accepting the invite is a separate step");

        using var check = _host.NewScope();
        var guardian = await check.Context.Guardians.SingleAsync();
        guardian.UserId.Should().Be(me.UserId);
        me.Guardian.GuardianId.Should().Be(guardian.Id);
        (await check.Context.GuardianAccesses.SingleAsync()).Status.Should().Be(GuardianAccessStatus.Invited);
    }

    [Fact]
    public async Task Guardian_registration_refuses_an_expired_invite_a_different_email_or_a_taken_email()
    {
        await SeedInviteAsync("expired", "ana.santos@example.org", _host.Clock.UtcNow.AddMinutes(-1), "1012345678");
        await SeedInviteAsync("valid", "ana.santos@example.org", _host.Clock.UtcNow.AddDays(14), "1023456789");
        await _host.SeedAsync(s => s.AddUser("ana.santos@example.org", RoleConstants.Student));

        using var scope = _host.NewScope();
        (await scope.Account.RegisterGuardianAsync(GuardianRequest("expired", "ana.santos@example.org"), default)).ErrorCode.Should().Be(GuardianErrorCodes.InviteExpired);
        (await scope.Account.RegisterGuardianAsync(GuardianRequest("unknown", "ana.santos@example.org"), default)).ErrorCode.Should().Be(GuardianErrorCodes.InviteExpired);
        (await scope.Account.RegisterGuardianAsync(GuardianRequest("valid", "someone.else@example.org"), default)).ErrorCode.Should().Be(GuardianErrorCodes.InviteEmailMismatch);
        (await scope.Account.RegisterGuardianAsync(GuardianRequest("valid", "ana.santos@example.org"), default)).ErrorCode.Should().Be(AuthErrorCodes.EmailTaken);
    }

    private static GuardianRegisterRequest GuardianRequest(string invite, string email) => new()
    {
        Email = email,
        Password = NewPassword,
        FirstName = " Ana ",
        LastName = "Santos",
        UserName = "Ana.S",
        PhoneNumber = "508-555-0142",
        InviteToken = invite,
    };

    private static RegisterRequest StudentRequest(string email, string password, string userName = "new.student", string? phoneNumber = null) => new()
    {
        FirstName = " Jordan ",
        LastName = "Pierre ",
        UserName = userName,
        Email = email,
        PhoneNumber = phoneNumber,
        Password = password,
    };

    private Task SeedInviteAsync(string invite, string email, DateTime expiresAt, string sasid) =>
        _host.SeedAsync(s =>
        {
            var student = s.AddStudent(null, LinkStatus.LinkedByVerification, sasid: sasid);
            return s.Context.GuardianAccesses.Add(new GuardianAccess
            {
                Student = student,
                InviteEmail = email,
                RelationshipCode = "PARENT",
                Status = GuardianAccessStatus.Invited,
                InviteTokenHash = SecureToken.Hash(invite),
                InvitedAt = _host.Clock.UtcNow.AddDays(-1),
                ExpiresAt = expiresAt,
            }).Entity;
        });

    private async Task<Application.Models.Auth.AuthSession<ConsoleMeDto>> SignInConsoleAsync(string email)
    {
        _host.CurrentUser = new();
        using var scope = _host.NewScope();
        var session = (await scope.Auth.SignInConsoleAsync(new LoginRequest { UserNameOrEmail = email, Password = AccountSeeder.Password }, default)).Data!;
        _host.SignInAs(session);
        return session;
    }
}
