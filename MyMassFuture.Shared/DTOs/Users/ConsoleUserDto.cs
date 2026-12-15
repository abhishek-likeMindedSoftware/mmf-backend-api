using MyMassFuture.Shared.DTOs.Common;

namespace MyMassFuture.Shared.DTOs.Users;

/// <summary>A role as the console shows it: the key the API checks and the name people read.</summary>
public sealed record RoleRef(string Key, string Name);

/// <summary>A console account (<c>GET /console/users</c> and <c>/console/users/{id}</c>, DHE_CONSOLE_PLAN.md section 8.3).</summary>
public sealed record ConsoleUserDto(
    Guid Id,
    string UserName,
    string Email,
    string FirstName,
    string LastName,
    string DisplayName,
    string? PhoneNumber,
    IReadOnlyList<RoleRef> Roles,
    InstitutionRef? Institution,
    bool IsActive,
    bool MustChangePassword,
    DateTime? LastSignInAt);
