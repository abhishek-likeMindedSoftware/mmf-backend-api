using System.ComponentModel.DataAnnotations;
using MyMassFuture.Shared.DTOs.Auth;

namespace MyMassFuture.Shared.DTOs.Users;

// Bodies of the console Users endpoints (DHE_CONSOLE_PLAN.md section 8.3). Shape checks are here; the role, college,
// password and uniqueness rules are checked by UserService.

/// <summary><c>POST /console/users</c>: a new console account with the first password the administrator chooses.</summary>
public sealed class CreateUserRequest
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

    /// <summary>Set once, here; later changes go through reset password or the user's own change password.</summary>
    [Required, MaxLength(AuthFieldLimits.Password)]
    public string Password { get; set; } = string.Empty;

    /// <summary>True: the user must choose their own password at first sign-in.</summary>
    public bool MustChangePassword { get; set; } = true;

    /// <summary>Role keys (<c>RoleConstants</c>).</summary>
    [Required, MinLength(1)]
    public List<string> Roles { get; set; } = [];

    /// <summary>Required for the Institution User role, null for staff roles.</summary>
    public string? InstitutionCode { get; set; }

    [Required]
    public string Reason { get; set; } = string.Empty;
}

/// <summary><c>PUT /console/users/{id}</c>. The username and password do not change here; the email changes only for a Super Administrator.</summary>
public sealed class UpdateUserRequest
{
    /// <summary>Optional. Empty or the current email changes nothing; a different one is accepted from a Super Administrator only.</summary>
    [EmailAddress, MaxLength(AuthFieldLimits.Email)]
    public string? Email { get; set; }

    [Required, MaxLength(AuthFieldLimits.Name)]
    public string FirstName { get; set; } = string.Empty;

    [Required, MaxLength(AuthFieldLimits.Name)]
    public string LastName { get; set; } = string.Empty;

    /// <summary>Optional; empty clears it.</summary>
    [MaxLength(AuthFieldLimits.Phone)]
    [RegularExpression(AuthFieldLimits.PhonePattern, ErrorMessage = AuthFieldLimits.PhoneMessage)]
    public string? PhoneNumber { get; set; }

    [Required, MinLength(1)]
    public List<string> Roles { get; set; } = [];

    public string? InstitutionCode { get; set; }

    public bool IsActive { get; set; } = true;

    [Required]
    public string Reason { get; set; } = string.Empty;
}

/// <summary>The user and the one-time temporary password from a reset (shown once, never stored).</summary>
public sealed record TemporaryPasswordDto(ConsoleUserDto User, string TemporaryPassword);
