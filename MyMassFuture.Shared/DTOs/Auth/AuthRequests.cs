using System.ComponentModel.DataAnnotations;

namespace MyMassFuture.Shared.DTOs.Auth;

// Request bodies of the auth endpoints (MASTER_PLAN.md section 5.5, STUDENT_GUARDIAN_PORTAL_PLAN.md and
// DHE_CONSOLE_PLAN.md section 8). Shape checks are here; the password rule is checked by AuthService (AUTH_WEAK_PASSWORD).

/// <summary>Sign-in with the email or the username, and the password, for both apps.</summary>
public sealed class LoginRequest
{
    /// <summary>An email (it contains "@") or a username.</summary>
    [Required, MaxLength(AuthFieldLimits.Email)]
    public string UserNameOrEmail { get; set; } = string.Empty;

    [Required, MaxLength(AuthFieldLimits.Password)]
    public string Password { get; set; } = string.Empty;
}

/// <summary>A student creates a portal account.</summary>
public sealed class RegisterRequest
{
    [Required, MaxLength(AuthFieldLimits.Name)]
    public string FirstName { get; set; } = string.Empty;

    [Required, MaxLength(AuthFieldLimits.Name)]
    public string LastName { get; set; } = string.Empty;

    [Required, MinLength(AuthFieldLimits.UserNameMin), MaxLength(AuthFieldLimits.UserName)]
    [RegularExpression(AuthFieldLimits.UserNamePattern, ErrorMessage = AuthFieldLimits.UserNameMessage)]
    public string UserName { get; set; } = string.Empty;

    [Required, EmailAddress, MaxLength(AuthFieldLimits.Email)]
    public string Email { get; set; } = string.Empty;

    /// <summary>Optional.</summary>
    [MaxLength(AuthFieldLimits.Phone)]
    [RegularExpression(AuthFieldLimits.PhonePattern, ErrorMessage = AuthFieldLimits.PhoneMessage)]
    public string? PhoneNumber { get; set; }

    [Required, MaxLength(AuthFieldLimits.Password)]
    public string Password { get; set; } = string.Empty;
}

/// <summary>A guardian creates an account from an invite link.</summary>
public sealed class GuardianRegisterRequest
{
    [Required, EmailAddress, MaxLength(AuthFieldLimits.Email)]
    public string Email { get; set; } = string.Empty;

    [Required, MaxLength(AuthFieldLimits.Password)]
    public string Password { get; set; } = string.Empty;

    [Required, MaxLength(AuthFieldLimits.Name)]
    public string FirstName { get; set; } = string.Empty;

    [Required, MaxLength(AuthFieldLimits.Name)]
    public string LastName { get; set; } = string.Empty;

    [Required, MinLength(AuthFieldLimits.UserNameMin), MaxLength(AuthFieldLimits.UserName)]
    [RegularExpression(AuthFieldLimits.UserNamePattern, ErrorMessage = AuthFieldLimits.UserNameMessage)]
    public string UserName { get; set; } = string.Empty;

    /// <summary>Optional.</summary>
    [MaxLength(AuthFieldLimits.Phone)]
    [RegularExpression(AuthFieldLimits.PhonePattern, ErrorMessage = AuthFieldLimits.PhoneMessage)]
    public string? PhoneNumber { get; set; }

    [Required, MaxLength(AuthFieldLimits.Token)]
    public string InviteToken { get; set; } = string.Empty;
}

/// <summary>The token from the verification email.</summary>
public sealed class VerifyEmailRequest
{
    [Required, MaxLength(AuthFieldLimits.Token)]
    public string Token { get; set; } = string.Empty;
}

public sealed class ForgotPasswordRequest
{
    [Required, EmailAddress, MaxLength(AuthFieldLimits.Email)]
    public string Email { get; set; } = string.Empty;
}

/// <summary>The token from the reset email and the new password.</summary>
public sealed class ResetPasswordRequest
{
    [Required, MaxLength(AuthFieldLimits.Token)]
    public string Token { get; set; } = string.Empty;

    [Required, MaxLength(AuthFieldLimits.Password)]
    public string NewPassword { get; set; } = string.Empty;
}

/// <summary>Change the password while signed in; required at a staff user's first sign-in.</summary>
public sealed class ChangePasswordRequest
{
    [Required, MaxLength(AuthFieldLimits.Password)]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required, MaxLength(AuthFieldLimits.Password)]
    public string NewPassword { get; set; } = string.Empty;
}

/// <summary>
/// Body of <c>POST /auth/refresh</c> and <c>POST /auth/logout</c>: which app's refresh cookie to use.
/// No body, or <c>portal</c>, means the portal.
/// </summary>
public sealed class AppSessionRequest
{
    [RegularExpression("^(portal|console)$", ErrorMessage = "Use portal or console.")]
    public string? App { get; set; }
}

/// <summary>Field length limits shared by the request classes and the service.</summary>
public static class AuthFieldLimits
{
    /// <summary>Matches <c>AppUser.Email</c> string(150).</summary>
    public const int Email = 150;

    /// <summary>Long enough for passphrases, short enough to keep hashing cheap.</summary>
    public const int Password = 128;

    /// <summary>Matches <c>AppUser.FirstName</c>, <c>AppUser.LastName</c> and the guardian's names, string(60).</summary>
    public const int Name = 60;

    public const int UserNameMin = 3;

    /// <summary>Matches <c>AppUser.UserName</c> string(50).</summary>
    public const int UserName = 50;

    /// <summary>
    /// Letters, digits, dots, hyphens and underscores, starting with a letter or digit; any case (stored lower case).
    /// Never "@", so sign-in can tell a username from an email.
    /// </summary>
    public const string UserNamePattern = "^[A-Za-z0-9][A-Za-z0-9._-]*$";

    public const string UserNameMessage = "Use letters, numbers, dots, hyphens or underscores, starting with a letter or number.";

    /// <summary>Matches <c>AppUser.PhoneNumber</c> string(20).</summary>
    public const int Phone = 20;

    /// <summary>Digits with optional spaces, dots, hyphens, brackets and a leading +: 7 to 20 characters.</summary>
    public const string PhonePattern = @"^\+?[0-9][0-9 ().-]{5,18}[0-9]$";

    public const string PhoneMessage = "Enter a phone number like 617-555-0100.";

    /// <summary>Tokens are 43 base64url characters; the limit only stops oversized input.</summary>
    public const int Token = 200;
}

/// <summary>The single-use code the console handed to the portal to start an impersonation session.</summary>
public sealed class ImpersonationRedeemRequest
{
    [Required, MaxLength(AuthFieldLimits.Token)]
    public string Code { get; set; } = string.Empty;
}
