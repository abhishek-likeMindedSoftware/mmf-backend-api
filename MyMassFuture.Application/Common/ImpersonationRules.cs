using MyMassFuture.Application.Services.Auth;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Application.Common;

/// <summary>
/// Who may impersonate whom (MASTER_PLAN.md section 5.2, "Impersonation"). Checked when the console asks, when the
/// portal redeems the handoff code, and at every refresh, so a change (a removed role, a turned-off account, an
/// unlinked record) ends the session at the next refresh.
/// </summary>
public static class ImpersonationRules
{
    /// <summary>What a student-only action answers while staff impersonate (IMPERSONATION_NOT_ALLOWED).</summary>
    public const string StudentOnlyMessage = "Only the student can do this. It is turned off while staff are signed in as the student.";

    /// <summary>An active, unlocked Super Administrator, Program Administrator or Operations Analyst.</summary>
    public static bool CanImpersonate(AppUser staff, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(staff);
        return staff.IsActive
            && !(staff.LockoutEndAt > utcNow)
            && AccountSessionFactory.RolesOf(staff).Any(RoleConstants.StaffOperatorRoles.Contains);
    }

    /// <summary>
    /// An active student account with a confirmed email and no console role (staff can never be impersonated). The
    /// caller also checks that the account is linked to a student record.
    /// </summary>
    public static bool CanBeImpersonated(AppUser student)
    {
        ArgumentNullException.ThrowIfNull(student);
        var roles = AccountSessionFactory.RolesOf(student);
        return student.IsActive
            && student.EmailVerifiedAt is not null
            && roles.Contains(RoleConstants.Student)
            && !AccountSessionFactory.CanUseApp(roles, AppNames.Console);
    }
}
