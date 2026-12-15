using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Users;

/// <summary>A console role (<c>GET /console/roles</c>, DHE_CONSOLE_PLAN.md section 8.3).</summary>
/// <param name="IsSystem">Built in: the key and audience cannot change.</param>
/// <param name="IsLocked">Super Administrator: always every permission, never edited.</param>
/// <param name="UserCount">Console accounts holding the role, active or not.</param>
public sealed record RoleDto(
    string Key,
    string Name,
    string Description,
    RoleAudience Audience,
    IReadOnlyList<string> Permissions,
    bool IsSystem,
    bool IsLocked,
    int UserCount);
