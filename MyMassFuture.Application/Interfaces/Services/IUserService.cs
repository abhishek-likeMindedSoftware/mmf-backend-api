using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Users;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Console accounts (DHE_CONSOLE_PLAN.md section 8.3): Program and Super Administrators add, edit and reset users.
/// Only a Super Administrator gives or takes the Super Administrator role. Every change is audited with its reason.
/// </summary>
public interface IUserService
{
    Task<ServiceResult<ConsoleUserDto>> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>A new account with the password the administrator chose, which they may require the user to change.</summary>
    Task<ServiceResult<ConsoleUserDto>> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken);

    /// <summary>Names, phone, roles, college and active; never the email, username or password.</summary>
    Task<ServiceResult<ConsoleUserDto>> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken cancellationToken);

    /// <summary>A new temporary password the user must change at next sign-in; every session of the user ends.</summary>
    Task<ServiceResult<TemporaryPasswordDto>> ResetPasswordAsync(Guid id, ReasonRequest request, CancellationToken cancellationToken);
}
