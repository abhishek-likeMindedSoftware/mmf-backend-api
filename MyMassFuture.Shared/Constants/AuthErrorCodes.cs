namespace MyMassFuture.Shared.Constants;

/// <summary>
/// <c>errorCode</c> values of the auth endpoints (STUDENT_GUARDIAN_PORTAL_PLAN.md section 8.5 and DHE_CONSOLE_PLAN.md
/// section 8). The front ends map each code to the message in those tables.
/// </summary>
public static class AuthErrorCodes
{
    /// <summary>Wrong email, username or password, an inactive account, or an account of the other app.</summary>
    public const string InvalidCredentials = "AUTH_INVALID_CREDENTIALS";

    /// <summary>Too many failed passwords; sign-in is locked for <c>Auth:LockoutMinutes</c>.</summary>
    public const string LockedOut = "AUTH_LOCKED_OUT";

    /// <summary>A portal account that has not confirmed its email.</summary>
    public const string EmailNotVerified = "AUTH_EMAIL_NOT_VERIFIED";

    public const string EmailTaken = "AUTH_EMAIL_TAKEN";

    /// <summary>Another account already has this username.</summary>
    public const string UserNameTaken = "AUTH_USERNAME_TAKEN";

    /// <summary>Fewer than 10 characters, no letter, no number, or equal to the email.</summary>
    public const string WeakPassword = "AUTH_WEAK_PASSWORD";

    /// <summary>The new password is the same as the current one.</summary>
    public const string PasswordReused = "AUTH_PASSWORD_REUSED";

    /// <summary>A verification or reset token that is unknown, expired or already used.</summary>
    public const string TokenInvalid = "AUTH_TOKEN_INVALID";

    /// <summary>The refresh cookie is missing, expired, revoked or reused (401).</summary>
    public const string SessionEnded = "AUTH_SESSION_ENDED";
}

/// <summary>Guardian invite codes used by guardian registration; B10 adds the rest of the guardian codes here.</summary>
public static class GuardianErrorCodes
{
    public const string InviteExpired = "GUARDIAN_INVITE_EXPIRED";
    public const string InviteEmailMismatch = "GUARDIAN_INVITE_EMAIL_MISMATCH";
}
