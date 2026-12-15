using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Application.Common;

/// <summary>
/// The one-click demo sign-in personas (STUDENT_GUARDIAN_PORTAL_PLAN.md section 10.2, DHE_CONSOLE_PLAN.md section 10.1,
/// 06-seed-data.md). Each key signs in to the seeded account with that email; the seed (B4) creates the accounts.
/// </summary>
public static class DemoPersonas
{
    public static readonly IReadOnlyList<DemoPersona> All =
    [
        new("maya", "maya.santos@example.org", "Maya Santos", "Linked student who claimed a spot at Salem State", RoleConstants.Student, AppNames.Portal),
        // The same account as maya: the demo reset puts Maya back in the state before her claim.
        new("maya-fresh", "maya.santos@example.org", "Maya Santos (before claiming)", "Linked student with offers and no claim yet", RoleConstants.Student, AppNames.Portal),
        new("jordan", "jordan.pierre@example.org", "Jordan Pierre", "Student who still needs to answer the identity questions", RoleConstants.Student, AppNames.Portal),
        new("lin", "lin.chen@example.org", "Lin Chen", "Student whose record is locked", RoleConstants.Student, AppNames.Portal),
        new("ana", "ana.santos@example.org", "Ana Santos", "Maya's mother, following along as a guardian", RoleConstants.Guardian, AppNames.Portal),
        new("superadmin", "superadmin@example.org", "Super Admin", "Super Administrator: everything, including users and roles", RoleConstants.SuperAdministrator, AppNames.Console),
        new("erin", "erin.walsh@example.org", "Erin Walsh", "DHE Program Administrator", RoleConstants.ProgramAdministrator, AppNames.Console),
        new("luis", "luis.ortega@example.org", "Luis Ortega", "DHE Operations Analyst", RoleConstants.OperationsAnalyst, AppNames.Console),
        new("dana", "dana.kim@example.org", "Dana Kim", "Institution user at Salem State University", RoleConstants.InstitutionUser, AppNames.Console),
        new("readonly", "readonly.demo@example.org", "Read-only demo", "DHE staff with read-only access", RoleConstants.ReadOnly, AppNames.Console),
    ];

    public static DemoPersona? Find(string key) =>
        All.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));
}

/// <summary>A demo persona: the button text and the seeded account it signs in to.</summary>
public sealed record DemoPersona(string Key, string Email, string DisplayName, string Description, string Role, string App);
