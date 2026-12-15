using Microsoft.EntityFrameworkCore;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Users;

namespace MyMassFuture.Application.Tests.Auth;

/// <summary>One-click persona sign-in (MASTER_PLAN.md section 5.2).</summary>
public sealed class DemoAuthServiceTests : IDisposable
{
    private readonly AuthTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Everything_is_not_found_when_demo_is_off()
    {
        await _host.SeedAsync(s => s.AddUser("erin.walsh@example.org", RoleConstants.ProgramAdministrator));
        _host.Environment.DemoEnabled = false;

        using var scope = _host.NewScope();
        scope.Demo.GetPersonas(AppNames.Console).Kind.Should().Be(ServiceResultKind.NotFound);
        (await scope.Demo.SignInAsync("erin", default)).Kind.Should().Be(ServiceResultKind.NotFound);
    }

    [Fact]
    public void Personas_are_listed_per_app()
    {
        using var scope = _host.NewScope();

        scope.Demo.GetPersonas(null).Data!.Select(p => p.Key).Should().Equal("maya", "maya-fresh", "jordan", "lin", "ana");
        scope.Demo.GetPersonas(AppNames.Console).Data!.Select(p => p.Key).Should().Equal("superadmin", "erin", "luis", "dana", "readonly");
    }

    [Fact]
    public async Task A_console_persona_signs_in_without_a_password()
    {
        var erin = await _host.SeedAsync(s => s.AddUser("erin.walsh@example.org", RoleConstants.ProgramAdministrator));

        using var scope = _host.NewScope();
        var result = await scope.Demo.SignInAsync("ERIN", default);

        result.Data!.Portal.Should().BeNull();
        var user = result.Data.Console!.User;
        user.Roles.Should().Equal(new RoleRef(RoleConstants.ProgramAdministrator, "Program Administrator"));
        user.Permissions.Should().Contain(new[] { PermissionConstants.UsersManage, PermissionConstants.ProfileTemplatesEdit })
            .And.NotContain(new[] { PermissionConstants.RolesManage, PermissionConstants.DeliveriesAcknowledge });
        result.Data.Console.App.Should().Be(AppNames.Console);

        using var check = _host.NewScope();
        var audit = await check.Context.AuditLogs.SingleAsync(a => a.Action == "Auth.DemoSignedIn");
        audit.ActorUserId.Should().Be(erin.Id);
        audit.NewValue.Should().Be("erin");
    }

    [Fact]
    public async Task A_portal_persona_gets_a_portal_session()
    {
        await _host.SeedAsync(s => s.AddUser("ana.santos@example.org", RoleConstants.Guardian));

        using var scope = _host.NewScope();
        var result = await scope.Demo.SignInAsync("ana", default);

        result.Data!.Console.Should().BeNull();
        result.Data.Portal!.User.Roles.Should().Equal(RoleConstants.Guardian);
    }

    [Fact]
    public async Task An_unknown_unseeded_or_mismatched_persona_is_not_found()
    {
        // Dana's email exists but without the InstitutionUser role, so it is not the persona.
        await _host.SeedAsync(s => s.AddUser("dana.kim@example.org", RoleConstants.ReadOnly));

        using var scope = _host.NewScope();
        (await scope.Demo.SignInAsync("nobody", default)).Kind.Should().Be(ServiceResultKind.NotFound);
        (await scope.Demo.SignInAsync("luis", default)).Kind.Should().Be(ServiceResultKind.NotFound);
        (await scope.Demo.SignInAsync("dana", default)).Kind.Should().Be(ServiceResultKind.NotFound);
    }
}
