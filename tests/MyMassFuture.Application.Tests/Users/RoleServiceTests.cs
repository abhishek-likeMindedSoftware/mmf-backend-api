using MyMassFuture.Application.Services.Users;
using MyMassFuture.Application.Tests.Auth;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Users;

/// <summary>Console roles and the permissions they grant (DHE_CONSOLE_PLAN.md sections 7.3 and 8.3).</summary>
public sealed class RoleServiceTests : IDisposable
{
    private readonly AuthTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Roles_are_listed_in_order_with_their_permissions_and_user_counts()
    {
        await _host.SeedAsync(s =>
        {
            s.AddUser("erin.walsh@example.org", RoleConstants.ProgramAdministrator);
            s.AddUser("luis.ortega@example.org", RoleConstants.OperationsAnalyst);
            s.AddUser("pat.lee@example.org", RoleConstants.OperationsAnalyst, isActive: false);
            s.AddUser("maya.santos@example.org", RoleConstants.Student);
            return 0;
        });

        using var scope = _host.NewScope();
        var result = await new RoleService(new AccountRepository(scope.Context)).GetRolesAsync(default);

        result.Success.Should().BeTrue(result.Message);
        var roles = result.Data!;
        roles.Select(r => r.Key).Should().Equal(
            RoleConstants.SuperAdministrator, RoleConstants.ProgramAdministrator, RoleConstants.OperationsAnalyst,
            RoleConstants.ReadOnly, RoleConstants.InstitutionUser);
        roles.Should().OnlyContain(r => r.IsSystem);

        var super = roles[0];
        super.Name.Should().Be("Super Administrator");
        super.IsLocked.Should().BeTrue();
        super.Permissions.Should().Equal(PermissionConstants.All);
        super.UserCount.Should().Be(0);

        roles[1].UserCount.Should().Be(1);
        roles[2].UserCount.Should().Be(2, "inactive accounts still hold the role");
        roles[4].Audience.Should().Be(RoleAudience.Institution);
        roles.Take(4).Should().OnlyContain(r => r.Audience == RoleAudience.Staff);
    }

    [Fact]
    public void Only_the_Super_Administrator_manages_roles_and_only_college_users_acknowledge_deliveries()
    {
        foreach (var role in BuiltInRoles.All)
        {
            role.Permissions.Contains(PermissionConstants.RolesManage).Should().Be(role.Key == RoleConstants.SuperAdministrator, role.Key);
            role.Permissions.Should().OnlyContain(p => PermissionConstants.All.Contains(p), role.Key);
        }

        BuiltInRoles.PermissionsOf([RoleConstants.InstitutionUser]).Should().Contain(PermissionConstants.DeliveriesAcknowledge)
            .And.NotContain(PermissionConstants.StudentsView);
        BuiltInRoles.PermissionsOf([RoleConstants.ReadOnly]).Should().Contain(PermissionConstants.AuditView)
            .And.NotContain(new[] { PermissionConstants.StudentsUnlock, PermissionConstants.WorkQueueView });
    }

    [Fact]
    public void Permissions_of_several_roles_are_their_union_in_catalog_order_and_portal_roles_grant_nothing()
    {
        BuiltInRoles.PermissionsOf([RoleConstants.Student, RoleConstants.Guardian]).Should().BeEmpty();

        var both = BuiltInRoles.PermissionsOf([RoleConstants.ReadOnly, RoleConstants.OperationsAnalyst]);
        both.Should().Contain(new[] { PermissionConstants.AuditView, PermissionConstants.StudentsUnlock }).And.OnlyHaveUniqueItems();
        both.Should().Equal(PermissionConstants.All.Where(both.Contains));
    }
}
