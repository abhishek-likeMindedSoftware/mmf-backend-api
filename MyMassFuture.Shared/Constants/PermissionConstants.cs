namespace MyMassFuture.Shared.Constants;

/// <summary>
/// Console permission keys (DHE_CONSOLE_PLAN.md section 7.3). The console checks these, never role names; the
/// front-end catalog with labels is <c>FrontendConsole/src/auth/permissions.ts</c> and must list the same keys.
/// </summary>
public static class PermissionConstants
{
    public const string OverviewView = "overview.view";
    public const string WorkQueueView = "workQueue.view";

    public const string StudentsView = "students.view";
    public const string StudentsEditContact = "students.editContact";
    public const string StudentsEditRecord = "students.editRecord";
    public const string StudentsUnlock = "students.unlock";
    public const string StudentsLink = "students.link";
    public const string StudentsUnlink = "students.unlink";
    public const string StudentsPreview = "students.preview";
    public const string StudentsImpersonate = "students.impersonate";
    public const string ClaimsWithdrawOnBehalf = "claims.withdrawOnBehalf";
    public const string OffersWithdraw = "offers.withdraw";
    public const string StudentsManage = "students.manage";
    public const string OffersManage = "offers.manage";

    public const string OfferFilesManage = "offerFiles.manage";
    public const string DeliveriesView = "deliveries.view";
    public const string DeliveriesResend = "deliveries.resend";
    public const string DeliveriesAcknowledge = "deliveries.acknowledge";
    public const string DocumentRequestsManage = "documentRequests.manage";

    public const string ContentView = "content.view";
    public const string ContentEdit = "content.edit";
    public const string RulesManage = "rules.manage";
    public const string ProfileTemplatesView = "profileTemplates.view";
    public const string ProfileTemplatesEdit = "profileTemplates.edit";
    public const string ProfileLibraryView = "profileLibrary.view";
    public const string ReferenceView = "reference.view";
    public const string ReferenceEdit = "reference.edit";

    public const string ReportsView = "reports.view";

    public const string UsersManage = "users.manage";
    public const string RolesManage = "roles.manage";
    public const string AuditView = "audit.view";

    /// <summary>Seed missing system content (Super Administrator only).</summary>
    public const string SystemSeed = "system.seed";

    public const string DemoOutbox = "demo.outbox";
    public const string DemoReset = "demo.reset";

    /// <summary>Every permission, in the order of the console's role editor.</summary>
    public static readonly IReadOnlyList<string> All =
    [
        OverviewView, WorkQueueView,
        StudentsView, StudentsEditContact, StudentsEditRecord, StudentsUnlock, StudentsLink, StudentsUnlink, StudentsPreview, StudentsImpersonate, ClaimsWithdrawOnBehalf, OffersWithdraw,
        StudentsManage, OffersManage,
        OfferFilesManage, DeliveriesView, DeliveriesResend, DeliveriesAcknowledge, DocumentRequestsManage,
        ContentView, ContentEdit, RulesManage, ProfileTemplatesView, ProfileTemplatesEdit, ProfileLibraryView, ReferenceView, ReferenceEdit,
        ReportsView,
        UsersManage, RolesManage, AuditView, SystemSeed,
        DemoOutbox, DemoReset,
    ];
}
