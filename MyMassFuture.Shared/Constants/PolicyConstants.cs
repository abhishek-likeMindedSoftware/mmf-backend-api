namespace MyMassFuture.Shared.Constants;

/// <summary>
/// Authorization policy names (MASTER_PLAN.md section 5.3). Every controller and action names one of
/// these in <c>[Authorize(Policy = ...)]</c> or is marked <c>[AllowAnonymous]</c>.
/// </summary>
public static class PolicyConstants
{
    /// <summary>Any signed-in user of either app (logout, change password).</summary>
    public const string SignedIn = "SignedIn";

    /// <summary>A Student or Guardian signed in to the portal (<c>GET /api/auth/me</c>).</summary>
    public const string PortalUser = "PortalUser";

    /// <summary>Role Student, <c>app=portal</c>, with or without a linked record (Find your record and the identity questions).</summary>
    public const string StudentAccount = "StudentAccount";
    /// <summary>Role Student, <c>app=portal</c>, <c>student_id</c> present.</summary>
    public const string Student = "Student";

    /// <summary><see cref="Student"/> plus a linked record, checked on every request by <c>LinkedStudentHandler</c>.</summary>
    public const string LinkedStudent = "LinkedStudent";

    /// <summary>Role Guardian, <c>app=portal</c>.</summary>
    public const string Guardian = "Guardian";

    /// <summary>Any console role, <c>app=console</c>.</summary>
    public const string ConsoleUser = "ConsoleUser";

    /// <summary>SuperAdministrator, ProgramAdministrator, OperationsAnalyst or ReadOnly.</summary>
    public const string Staff = "Staff";

    /// <summary>SuperAdministrator, ProgramAdministrator or OperationsAnalyst.</summary>
    public const string StaffOperator = "StaffOperator";

    /// <summary>ProgramAdministrator or SuperAdministrator.</summary>
    public const string ProgramAdministrator = "ProgramAdministrator";

    /// <summary>SuperAdministrator only (seed missing system content).</summary>
    public const string SuperAdministrator = "SuperAdministrator";

    /// <summary>InstitutionUser with <c>institution_id</c> present.</summary>
    public const string InstitutionUser = "InstitutionUser";

    /// <summary>A guardian with a family session from a secure link (E21): the family cookie scheme only.</summary>
    public const string FamilyGuest = "FamilyGuest";

    /// <summary>Staff or InstitutionUser (deliveries, document requests).</summary>
    public const string DeliveryReader = "DeliveryReader";

    /// <summary>Program or Super Administrator, or Read-only (the audit log).</summary>
    public const string AuditReader = "AuditReader";
}
