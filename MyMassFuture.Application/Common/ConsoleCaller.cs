using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Application.Common;

/// <summary>What a console caller may do, read from the token's roles (scope from the token, never the URL).</summary>
public static class ConsoleCaller
{
    /// <summary>A Program Administrator or Super Administrator.</summary>
    public static bool IsAdministrator(ICurrentUser user) => RoleConstants.AdministratorRoles.Any(user.IsInRole);

    /// <summary>The college of an institution user; null for DHE staff.</summary>
    public static Guid? InstitutionScope(ICurrentUser user) =>
        user.IsInRole(RoleConstants.InstitutionUser) && !RoleConstants.StaffRoles.Any(user.IsInRole) ? user.InstitutionId ?? Guid.Empty : null;
}
