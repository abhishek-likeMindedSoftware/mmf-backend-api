namespace MyMassFuture.Shared.Constants;

/// <summary><c>errorCode</c> values of the console Users endpoints (DHE_CONSOLE_PLAN.md sections 8.3 and 8.5).</summary>
public static class UserErrorCodes
{
    public const string EmailTaken = "USER_EMAIL_TAKEN";
    public const string UserNameTaken = "USER_USERNAME_TAKEN";

    /// <summary>An Institution User without a college, or a staff user with one.</summary>
    public const string InstitutionRequired = "USER_INSTITUTION_REQUIRED";

    /// <summary>The Institution User role combined with a staff role.</summary>
    public const string RoleConflict = "USER_ROLE_CONFLICT";

    /// <summary>Removing your own administrator role, or deactivating yourself.</summary>
    public const string CannotChangeSelf = "USER_CANNOT_CHANGE_SELF";

    /// <summary>The change would leave no active Program or Super Administrator.</summary>
    public const string LastAdmin = "USER_LAST_ADMIN";
}
