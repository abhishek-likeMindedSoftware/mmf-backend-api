using MyMassFuture.Shared.Enums;
using P = MyMassFuture.Shared.Constants.PermissionConstants;

namespace MyMassFuture.Shared.Constants;

/// <summary>A built-in console role and its default permissions (DHE_CONSOLE_PLAN.md section 7.3).</summary>
public sealed record BuiltInRole(string Key, string Description, RoleAudience Audience, IReadOnlyList<string> Permissions, bool IsLocked)
{
    public string Name => RoleConstants.DisplayName(Key);
}

/// <summary>
/// The console roles and the permissions each one grants, the map in DHE_CONSOLE_PLAN.md section 7.3. Until roles are
/// stored and edited in Security > Roles, these are the permissions the API sends with the signed-in user; they also
/// match the role policies in <see cref="PolicyConstants"/>, which stay the security boundary.
/// </summary>
public static class BuiltInRoles
{
    private static readonly string[] StaffReaders =
    [
        P.OverviewView, P.StudentsView, P.StudentsPreview, P.DeliveriesView, P.ContentView,
        P.ProfileTemplatesView, P.ProfileLibraryView, P.ReferenceView, P.ReportsView,
    ];

    private static readonly string[] Operators =
    [
        .. StaffReaders,
        P.WorkQueueView, P.StudentsEditContact, P.StudentsEditRecord, P.StudentsUnlock, P.StudentsLink, P.StudentsImpersonate, P.OfferFilesManage,
        P.DeliveriesResend, P.DocumentRequestsManage, P.DemoOutbox,
    ];

    /// <summary>In the order the console lists them.</summary>
    public static readonly IReadOnlyList<BuiltInRole> All =
    [
        new(RoleConstants.SuperAdministrator, "Everything, including users and roles. Cannot be changed.",
            RoleAudience.Staff, P.All, IsLocked: true),
        new(RoleConstants.ProgramAdministrator, "Runs the program: settings, rules, content, users and every operation.",
            RoleAudience.Staff, P.All.Where(p => p is not (P.RolesManage or P.SystemSeed or P.DeliveriesAcknowledge)).ToArray(), IsLocked: false),
        new(RoleConstants.OperationsAnalyst, "Works the queue, students, offer files and deliveries.",
            RoleAudience.Staff, InCatalogOrder(Operators), IsLocked: false),
        new(RoleConstants.ReadOnly, "Sees the program without changing anything.",
            RoleAudience.Staff, InCatalogOrder([.. StaffReaders, P.AuditView]), IsLocked: false),
        new(RoleConstants.InstitutionUser, "A college user: sees only students who claimed a spot at their college.",
            RoleAudience.Institution,
            InCatalogOrder([P.OverviewView, P.DeliveriesView, P.DeliveriesAcknowledge, P.DocumentRequestsManage, P.ProfileTemplatesView, P.ReportsView]),
            IsLocked: false),
    ];

    /// <summary>Everything the roles allow together, in catalog order; roles that are not console roles grant nothing.</summary>
    public static IReadOnlyList<string> PermissionsOf(IEnumerable<string> roles)
    {
        var held = new HashSet<string>(roles, StringComparer.Ordinal);
        var granted = All.Where(r => held.Contains(r.Key)).SelectMany(r => r.Permissions).ToHashSet(StringComparer.Ordinal);
        return P.All.Where(granted.Contains).ToArray();
    }

    private static string[] InCatalogOrder(IReadOnlyCollection<string> permissions) => P.All.Where(permissions.Contains).ToArray();
}
