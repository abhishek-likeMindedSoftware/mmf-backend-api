using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Services.Users;
using MyMassFuture.Application.Tests.Auth;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Auth;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Users;
using MyMassFuture.Shared.Enums;
using MyMassFuture.TestSupport;

namespace MyMassFuture.Application.Tests.Users;

/// <summary>Console user management (DHE_CONSOLE_PLAN.md section 8.3) on SQLite, through the real auth services.</summary>
public sealed class UserServiceTests : IDisposable
{
    private const string Reason = "New analyst joining the admissions team";
    private const string ChosenPassword = "Chosen-pass-2027";

    private readonly AuthTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Create_adds_a_user_with_the_chosen_password_who_can_sign_in_by_username()
    {
        await SignInAsAsync(RoleConstants.SuperAdministrator);

        ServiceResult<ConsoleUserDto> result;
        using (var scope = _host.NewScope())
        {
            result = await scope.Users.CreateAsync(NewUser(mustChangePassword: false), default);
        }

        result.Success.Should().BeTrue(result.Message);
        var user = result.Data!;
        user.UserName.Should().Be("pat.lee");
        user.Email.Should().Be("pat.lee@example.org");
        user.FirstName.Should().Be("Pat");
        user.LastName.Should().Be("Lee");
        user.DisplayName.Should().Be("Pat Lee");
        user.PhoneNumber.Should().Be("617-555-0100");
        user.Roles.Should().Equal(new RoleRef(RoleConstants.OperationsAnalyst, "Operations Analyst"));
        user.MustChangePassword.Should().BeFalse();
        user.IsActive.Should().BeTrue();

        _host.CurrentUser = new FakeCurrentUser();
        using var signIn = _host.NewScope();
        var session = await signIn.Auth.SignInConsoleAsync(new LoginRequest { UserNameOrEmail = "Pat.Lee", Password = ChosenPassword }, default);
        session.Success.Should().BeTrue(session.Message);
        session.Data!.User.MustChangePassword.Should().BeFalse();

        var created = await signIn.Context.AuditLogs.SingleAsync(a => a.Action == "AppUser.Created" && a.EntityId == user.Id);
        created.Reason.Should().Be(Reason);
    }

    [Fact]
    public async Task Create_can_require_the_user_to_change_the_password_at_first_sign_in()
    {
        await SignInAsAsync(RoleConstants.ProgramAdministrator);

        using var scope = _host.NewScope();
        var result = await scope.Users.CreateAsync(NewUser(mustChangePassword: true), default);

        result.Data!.MustChangePassword.Should().BeTrue();
    }

    [Fact]
    public async Task Create_refuses_an_email_or_username_already_in_use_whatever_its_case()
    {
        await SignInAsAsync(RoleConstants.SuperAdministrator);
        await _host.SeedAsync(s => s.AddUser("pat.lee@example.org", RoleConstants.ReadOnly));

        using var scope = _host.NewScope();
        (await scope.Users.CreateAsync(NewUser(email: "PAT.LEE@example.org", userName: "someone.new"), default))
            .ErrorCode.Should().Be(UserErrorCodes.EmailTaken);
        (await scope.Users.CreateAsync(NewUser(email: "someone.new@example.org", userName: "Pat.Lee"), default))
            .ErrorCode.Should().Be(UserErrorCodes.UserNameTaken);
    }

    [Fact]
    public async Task Create_checks_the_reason_the_password_and_the_username()
    {
        await SignInAsAsync(RoleConstants.SuperAdministrator);

        using var scope = _host.NewScope();
        var noReason = NewUser();
        noReason.Reason = "short";
        (await scope.Users.CreateAsync(noReason, default)).ErrorCode.Should().Be(ErrorCodes.ReasonRequired);

        var weak = NewUser();
        weak.Password = "pat.lee";
        (await scope.Users.CreateAsync(weak, default)).ErrorCode.Should().Be(AuthErrorCodes.WeakPassword);

        var badName = NewUser(userName: "pat@lee");
        var result = await scope.Users.CreateAsync(badName, default);
        result.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        result.Errors.Should().ContainKey("userName");

        (await scope.Context.AppUsers.CountAsync()).Should().Be(1, "only the caller exists");
    }

    [Fact]
    public async Task Create_keeps_college_roles_and_staff_roles_apart()
    {
        await SignInAsAsync(RoleConstants.SuperAdministrator);
        await _host.SeedAsync(s => s.AddInstitution("SSU"));

        using var scope = _host.NewScope();
        (await scope.Users.CreateAsync(NewUser(roles: [RoleConstants.InstitutionUser]), default))
            .ErrorCode.Should().Be(UserErrorCodes.InstitutionRequired);
        (await scope.Users.CreateAsync(NewUser(roles: [RoleConstants.InstitutionUser, RoleConstants.ReadOnly], institutionCode: "SSU"), default))
            .ErrorCode.Should().Be(UserErrorCodes.RoleConflict);
        (await scope.Users.CreateAsync(NewUser(institutionCode: "SSU"), default))
            .ErrorCode.Should().Be(UserErrorCodes.InstitutionRequired);
        (await scope.Users.CreateAsync(NewUser(roles: [RoleConstants.Student]), default))
            .ErrorCode.Should().Be(ErrorCodes.ValidationFailed);

        var college = await scope.Users.CreateAsync(NewUser(roles: [RoleConstants.InstitutionUser], institutionCode: "SSU"), default);
        college.Success.Should().BeTrue(college.Message);
        college.Data!.Institution!.Code.Should().Be("SSU");
    }

    [Fact]
    public async Task Only_a_super_administrator_gives_or_takes_the_super_administrator_role()
    {
        await SignInAsAsync(RoleConstants.ProgramAdministrator);
        var superAdmin = await _host.SeedAsync(s => s.AddUser("other.super@example.org", RoleConstants.SuperAdministrator));

        using var scope = _host.NewScope();
        (await scope.Users.CreateAsync(NewUser(roles: [RoleConstants.SuperAdministrator]), default))
            .Kind.Should().Be(ServiceResultKind.Forbidden);
        (await scope.Users.UpdateAsync(superAdmin.Id, Update(roles: [RoleConstants.ReadOnly]), default))
            .Kind.Should().Be(ServiceResultKind.Forbidden);
        (await scope.Users.ResetPasswordAsync(superAdmin.Id, new ReasonRequest(Reason), default))
            .Kind.Should().Be(ServiceResultKind.Forbidden);
    }

    [Fact]
    public async Task Update_changes_names_phone_and_roles_and_leaves_the_password_alone()
    {
        await SignInAsAsync(RoleConstants.SuperAdministrator);
        var analyst = await _host.SeedAsync(s => s.AddUser("luis.ortega@example.org", RoleConstants.OperationsAnalyst));

        using (var scope = _host.NewScope())
        {
            var result = await scope.Users.UpdateAsync(analyst.Id, Update(roles: [RoleConstants.ReadOnly], phoneNumber: " 508-555-0199 "), default);

            result.Success.Should().BeTrue(result.Message);
            result.Data!.DisplayName.Should().Be("Luis Ortega-Ruiz");
            result.Data.PhoneNumber.Should().Be("508-555-0199");
            result.Data.UserName.Should().Be("luis.ortega");
            result.Data.Roles.Select(r => r.Key).Should().Equal(RoleConstants.ReadOnly);
        }

        _host.CurrentUser = new FakeCurrentUser();
        using var signIn = _host.NewScope();
        (await signIn.Auth.SignInConsoleAsync(new LoginRequest { UserNameOrEmail = "luis.ortega", Password = AccountSeeder.Password }, default))
            .Success.Should().BeTrue();
        (await signIn.Context.AppUserRoles.IgnoreQueryFilters().CountAsync(r => r.UserId == analyst.Id && r.IsDeleted))
            .Should().Be(1, "the removed role is soft deleted");
    }

    [Fact]
    public async Task You_cannot_deactivate_yourself_or_remove_the_last_administrator()
    {
        var me = await SignInAsAsync(RoleConstants.SuperAdministrator);

        using var scope = _host.NewScope();
        (await scope.Users.UpdateAsync(me.Id, Update(roles: [RoleConstants.SuperAdministrator], isActive: false), default))
            .ErrorCode.Should().Be(UserErrorCodes.CannotChangeSelf);
        (await scope.Users.UpdateAsync(me.Id, Update(roles: [RoleConstants.ReadOnly]), default))
            .ErrorCode.Should().Be(UserErrorCodes.CannotChangeSelf);

        var admin = await _host.SeedAsync(s => s.AddUser("erin.walsh@example.org", RoleConstants.ProgramAdministrator));
        using var deactivateMe = _host.NewScope();
        await deactivateMe.Context.AppUsers.Where(u => u.Id == me.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.IsActive, false));
        (await deactivateMe.Users.UpdateAsync(admin.Id, Update(roles: [RoleConstants.ProgramAdministrator], isActive: false), default))
            .ErrorCode.Should().Be(UserErrorCodes.LastAdmin);
    }

    [Fact]
    public async Task Deactivating_a_user_ends_their_sessions()
    {
        await SignInAsAsync(RoleConstants.SuperAdministrator);
        var analyst = await _host.SeedAsync(s => s.AddUser("luis.ortega@example.org", RoleConstants.OperationsAnalyst));
        var caller = _host.CurrentUser;
        _host.CurrentUser = new FakeCurrentUser();
        using (var signIn = _host.NewScope())
        {
            await signIn.Auth.SignInConsoleAsync(new LoginRequest { UserNameOrEmail = "luis.ortega", Password = AccountSeeder.Password }, default);
        }

        _host.CurrentUser = caller;
        using (var scope = _host.NewScope())
        {
            (await scope.Users.UpdateAsync(analyst.Id, Update(roles: [RoleConstants.OperationsAnalyst], isActive: false), default)).Success.Should().BeTrue();
        }

        using var check = _host.NewScope();
        (await check.Context.RefreshTokens.Where(t => t.UserId == analyst.Id).AllAsync(t => t.RevokedAt != null)).Should().BeTrue();
    }

    [Fact]
    public async Task Reset_password_gives_a_temporary_password_the_user_must_change()
    {
        await SignInAsAsync(RoleConstants.ProgramAdministrator);
        var analyst = await _host.SeedAsync(s => s.AddUser("luis.ortega@example.org", RoleConstants.OperationsAnalyst));

        ServiceResult<TemporaryPasswordDto> result;
        using (var scope = _host.NewScope())
        {
            result = await scope.Users.ResetPasswordAsync(analyst.Id, new ReasonRequest(Reason), default);
        }

        result.Success.Should().BeTrue(result.Message);
        result.Data!.TemporaryPassword.Should().StartWith("Temp-").And.HaveLength(15);
        result.Data.User.MustChangePassword.Should().BeTrue();

        _host.CurrentUser = new FakeCurrentUser();
        using var signIn = _host.NewScope();
        (await signIn.Auth.SignInConsoleAsync(new LoginRequest { UserNameOrEmail = "luis.ortega", Password = AccountSeeder.Password }, default))
            .ErrorCode.Should().Be(AuthErrorCodes.InvalidCredentials);
        var session = await signIn.Auth.SignInConsoleAsync(new LoginRequest { UserNameOrEmail = "luis.ortega", Password = result.Data.TemporaryPassword }, default);
        session.Data!.User.MustChangePassword.Should().BeTrue();
        (await signIn.Context.AuditLogs.SingleAsync(a => a.Action == UserService.PasswordResetAction)).Reason.Should().Be(Reason);
    }

    [Fact]
    public async Task Others_are_refused_and_portal_accounts_are_not_found()
    {
        var student = await _host.SeedAsync(s => s.AddUser("maya.santos@example.org", RoleConstants.Student));
        await SignInAsAsync(RoleConstants.SuperAdministrator);

        using (var scope = _host.NewScope())
        {
            (await scope.Users.GetAsync(student.Id, default)).Kind.Should().Be(ServiceResultKind.NotFound);
            (await scope.Users.UpdateAsync(student.Id, Update(roles: [RoleConstants.ReadOnly]), default)).Kind.Should().Be(ServiceResultKind.NotFound);
            (await scope.Users.ResetPasswordAsync(Guid.NewGuid(), new ReasonRequest(Reason), default)).Kind.Should().Be(ServiceResultKind.NotFound);
        }

        _host.CurrentUser = FakeCurrentUser.Staff("luis.ortega");
        using var analyst = _host.NewScope();
        (await analyst.Users.CreateAsync(NewUser(), default)).Kind.Should().Be(ServiceResultKind.Forbidden);
    }

    /// <summary>Seeds an account with the role and makes it the caller of the next scopes.</summary>
    private async Task<AppUser> SignInAsAsync(string role)
    {
        var user = await _host.SeedAsync(s => s.AddUser($"caller.{role.ToLowerInvariant()}@example.org", role));
        _host.CurrentUser = new FakeCurrentUser
        {
            IsAuthenticated = true,
            UserId = user.Id,
            UserName = user.UserName,
            Roles = [role],
            App = AppNames.Console,
            ActorType = ActorType.Staff,
            ActorId = $"staff:{user.UserName}",
        };
        return user;
    }

    private static CreateUserRequest NewUser(
        string email = "pat.lee@example.org",
        string userName = " Pat.Lee ",
        List<string>? roles = null,
        string? institutionCode = null,
        bool mustChangePassword = true) => new()
    {
        FirstName = " Pat ",
        LastName = "Lee",
        UserName = userName,
        Email = email,
        PhoneNumber = " 617-555-0100 ",
        Password = ChosenPassword,
        MustChangePassword = mustChangePassword,
        Roles = roles ?? [RoleConstants.OperationsAnalyst],
        InstitutionCode = institutionCode,
        Reason = Reason,
    };

    private static UpdateUserRequest Update(List<string> roles, bool isActive = true, string? phoneNumber = null) => new()
    {
        FirstName = "Luis",
        LastName = "Ortega-Ruiz",
        PhoneNumber = phoneNumber,
        Roles = roles,
        IsActive = isActive,
        Reason = Reason,
    };
}
