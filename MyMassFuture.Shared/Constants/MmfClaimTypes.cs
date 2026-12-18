namespace MyMassFuture.Shared.Constants;

/// <summary>
/// JWT claim names (MASTER_PLAN.md section 5.2). Short JWT names are kept as they are on the way in
/// (<c>MapInboundClaims = false</c>), so these are also the names on <c>HttpContext.User</c>.
/// </summary>
public static class MmfClaimTypes
{
    public const string Subject = "sub";
    public const string Name = "name";
    public const string Email = "email";
    public const string Role = "role";
    public const string SessionId = "sid";
    public const string App = "app";
    public const string StudentId = "student_id";
    public const string GuardianId = "guardian_id";
    public const string InstitutionId = "institution_id";
    public const string Scope = "scope";

    /// <summary>The guardian invitation (<c>GuardianAccess.Id</c>) a family session was opened with.</summary>
    public const string AccessId = "access_id";

    /// <summary>The staff user (username) behind a preview ("View as student") or impersonation token.</summary>
    public const string Actor = "act";

    /// <summary>The staff user's <c>AppUser.Id</c> behind an impersonation token; the token's <c>sub</c> is the student's account.</summary>
    public const string ImpersonatorId = "impersonator_id";
}

/// <summary>Values of the <c>app</c> claim.</summary>
public static class AppNames
{
    public const string Portal = "portal";
    public const string Console = "console";

    /// <summary>A guardian who opened a secure link: no account, one student, read-only plus consent (E21).</summary>
    public const string Family = "family";
}

/// <summary>Values of the <c>scope</c> claim.</summary>
public static class TokenScopes
{
    public const string Preview = "preview";

    /// <summary>A staff user signed in to the portal as a student ("Impersonate"), with the student's rights less a few.</summary>
    public const string Impersonation = "impersonation";
}
