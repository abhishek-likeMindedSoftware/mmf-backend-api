using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Common;

/// <summary>
/// How a caller is named in the audit trail (MASTER_PLAN.md section 5.4). Used by <c>ICurrentUser</c> for signed-in
/// callers and by the auth services for the account acting on an anonymous endpoint (sign-in, register, reset).
/// </summary>
public static class ActorIdentity
{
    public const string SystemActorId = "system";

    /// <summary>A preview or impersonation token acts for a student but is used by a staff member, so it is Staff.</summary>
    public static ActorType TypeFor(IReadOnlyCollection<string> roles, bool usedByStaff)
    {
        ArgumentNullException.ThrowIfNull(roles);

        if (usedByStaff || RoleConstants.StaffRoles.Any(roles.Contains))
        {
            return ActorType.Staff;
        }

        if (roles.Contains(RoleConstants.InstitutionUser))
        {
            return ActorType.Institution;
        }

        if (roles.Contains(RoleConstants.Student))
        {
            return ActorType.Student;
        }

        return roles.Contains(RoleConstants.Guardian) ? ActorType.Guardian : ActorType.System;
    }

    /// <summary><c>student:{id}</c>, <c>guardian:{id}</c>, <c>staff:{userName}</c>, <c>institution:{userName}</c> or <c>system</c>.</summary>
    public static string IdFor(ActorType type, string? userName, Guid? userId, Guid? studentId, Guid? guardianId) => type switch
    {
        ActorType.Student => $"student:{(studentId ?? userId)?.ToString()}",
        ActorType.Guardian => $"guardian:{(guardianId ?? userId)?.ToString()}",
        ActorType.Staff => $"staff:{userName}",
        ActorType.Institution => $"institution:{userName}",
        _ => SystemActorId,
    };
}
