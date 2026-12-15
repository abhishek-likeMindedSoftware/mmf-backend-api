using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Users;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>Console roles and their permissions (DHE_CONSOLE_PLAN.md sections 7.3 and 8.3).</summary>
public interface IRoleService
{
    /// <summary>Every console role with its permissions and how many accounts hold it.</summary>
    Task<ServiceResult<IReadOnlyList<RoleDto>>> GetRolesAsync(CancellationToken cancellationToken);
}
