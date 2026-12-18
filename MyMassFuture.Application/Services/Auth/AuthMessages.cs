namespace MyMassFuture.Application.Services.Auth;

/// <summary>
/// The user-facing messages of the auth error codes, as written in STUDENT_GUARDIAN_PORTAL_PLAN.md section 8.5 and
/// DHE_CONSOLE_PLAN.md section 8. The front ends show their own translated text for each code; these are the English defaults.
/// </summary>
internal static class AuthMessages
{
    public const string InvalidCredentials = "The email, username or password is not right.";
    public const string EmailNotVerified = "Check your email for the link to confirm your account.";
    public const string EmailTaken = "There is already an account with this email. Sign in instead.";
    public const string UserNameTaken = "That username is taken. Choose another one.";
    public const string WeakPassword = "Use at least 10 characters with a letter and a number.";
    public const string PasswordReused = "Choose a password you have not used here before.";
    public const string TokenInvalid = "This link has expired or was already used.";
    public const string SessionEnded = "Your session has ended. Please sign in again.";
    public const string InviteExpired = "This invitation has expired. Ask the student to send a new one.";
    public const string InviteEmailMismatch = "Sign in with the email address the invitation was sent to.";
    public const string AccountNotFound = "We could not find your account. Please sign in again.";

    public static string LockedOut(int minutes) => $"Too many tries. Wait {minutes} minutes, then try again.";
}

/// <summary>The explicit audit actions of the auth services (03-business-rules.md section 11).</summary>
internal static class AuthAuditActions
{
    public const string SignedIn = "Auth.SignedIn";
    public const string DemoSignedIn = "Auth.DemoSignedIn";
    public const string ImpersonationStarted = "Auth.ImpersonationStarted";
    public const string LockedOut = "Auth.LockedOut";
    public const string SignedOut = "Auth.SignedOut";
    public const string RefreshTokenReused = "Auth.RefreshTokenReused";
    public const string PasswordChanged = "Auth.PasswordChanged";
    public const string PasswordReset = "Auth.PasswordReset";
}
