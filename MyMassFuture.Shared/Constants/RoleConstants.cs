namespace MyMassFuture.Shared.Constants;

/// <summary>Role names carried in the JWT <c>role</c> claim (MASTER_PLAN.md section 5.3).</summary>
public static class RoleConstants
{
    public const string Student = "Student";
    public const string Guardian = "Guardian";
    /// <summary>Everything a Program Administrator can do, plus users and roles (DHE_CONSOLE_PLAN.md section 7.3).</summary>
    public const string SuperAdministrator = "SuperAdministrator";
    public const string ProgramAdministrator = "ProgramAdministrator";
    public const string OperationsAnalyst = "OperationsAnalyst";
    public const string ReadOnly = "ReadOnly";
    public const string InstitutionUser = "InstitutionUser";

    /// <summary>Roles that sign in to the Student Portal.</summary>
    public static readonly string[] PortalRoles = [Student, Guardian];

    /// <summary>DHE staff roles.</summary>
    public static readonly string[] StaffRoles = [SuperAdministrator, ProgramAdministrator, OperationsAnalyst, ReadOnly];

    /// <summary>Roles allowed wherever a Program Administrator is: the Program Administrator and the Super Administrator.</summary>
    public static readonly string[] AdministratorRoles = [SuperAdministrator, ProgramAdministrator];

    /// <summary>Staff roles that can change data.</summary>
    public static readonly string[] StaffOperatorRoles = [SuperAdministrator, ProgramAdministrator, OperationsAnalyst];

    /// <summary>Roles that read the audit log (the built-in roles holding <c>audit.view</c>): administrators and Read-only.</summary>
    public static readonly string[] AuditReaderRoles = [SuperAdministrator, ProgramAdministrator, ReadOnly];

    /// <summary>Every role that signs in to the DHE Console.</summary>
    public static readonly string[] ConsoleRoles = [SuperAdministrator, ProgramAdministrator, OperationsAnalyst, ReadOnly, InstitutionUser];

    private static readonly Dictionary<string, string> DisplayNames = new(StringComparer.OrdinalIgnoreCase)
    {
        [Student] = "Student",
        [Guardian] = "Parent or guardian",
        [SuperAdministrator] = "Super Administrator",
        [ProgramAdministrator] = "Program Administrator",
        [OperationsAnalyst] = "Operations Analyst",
        [ReadOnly] = "Read-only",
        [InstitutionUser] = "Institution User",
    };

    /// <summary>The name people see for a role ("Program Administrator"); an unknown key is shown as it is.</summary>
    public static string DisplayName(string role) => DisplayNames.TryGetValue(role, out var name) ? name : role;
}
