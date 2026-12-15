using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Users;

namespace MyMassFuture.Application.Services.Users;

/// <summary>
/// Console roles: the built-in roles of <see cref="BuiltInRoles"/> with their user counts. Adding and editing roles
/// (POST and PUT <c>/console/roles</c>) needs roles stored with their permissions and is not built yet.
/// </summary>
public sealed class RoleService : IRoleService
{
    private readonly IAccountRepository _accounts;

    public RoleService(IAccountRepository accounts)
    {
        _accounts = accounts;
    }

    public async Task<ServiceResult<IReadOnlyList<RoleDto>>> GetRolesAsync(CancellationToken cancellationToken)
    {
        var counts = await _accounts.CountUsersByRoleAsync(RoleConstants.ConsoleRoles, cancellationToken);
        IReadOnlyList<RoleDto> roles = BuiltInRoles.All
            .Select(role => new RoleDto(
                role.Key,
                role.Name,
                role.Description,
                role.Audience,
                role.Permissions,
                IsSystem: true,
                role.IsLocked,
                counts.GetValueOrDefault(role.Key)))
            .ToList();
        return ServiceResult<IReadOnlyList<RoleDto>>.Ok(roles);
    }
}
