using MyMassFuture.Core.Auditing;

namespace MyMassFuture.Core.Entities;

/// <summary>
/// A sign-in account for every kind of user (MASTER_PLAN.md section 5). Never stores a plain password or token.
/// A student reaches its record through <see cref="Student.User"/>, a guardian through <see cref="Guardian.User"/>.
/// </summary>
public class AppUser : BaseEntity
{
    /// <summary>
    /// The username, lower case: 3 to 50 letters, digits, dots, hyphens or underscores, starting with a letter or digit
    /// and never containing "@" (so sign-in can tell it from an email). Unique. Users sign in with it or the email.
    /// </summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>Lower case. Unique.</summary>
    public string Email { get; set; } = string.Empty;

    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    /// <summary>Optional. Stored as entered, trimmed.</summary>
    public string? PhoneNumber { get; set; }

    /// <summary>Students and guardians must verify before signing in.</summary>
    public DateTime? EmailVerifiedAt { get; set; }

    /// <summary>ASP.NET Core <c>PasswordHasher&lt;AppUser&gt;</c> output.</summary>
    [NotAudited]
    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>"First Last", kept by the services that set the names.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Deactivated users cannot sign in or refresh.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>True for staff accounts created with a temporary password.</summary>
    public bool MustChangePassword { get; set; }

    // The sign-in counters change on every sign-in. They are not audited field by field; AuthService writes the
    // explicit actions Auth.SignedIn and Auth.LockedOut instead.

    /// <summary>Reset on a successful sign-in.</summary>
    [NotAudited]
    public int FailedLoginCount { get; set; }

    /// <summary>Sign-in lockout (not the student record lock).</summary>
    [NotAudited]
    public DateTime? LockoutEndAt { get; set; }

    [NotAudited]
    public DateTime? LastLoginAt { get; set; }

    /// <summary>Set for Institution Users only; drives institution scoping.</summary>
    public Guid? InstitutionId { get; set; }
    public Institution? Institution { get; set; }

    /// <summary>Reserved for MyMassGov later.</summary>
    public string? ExternalProvider { get; set; }

    /// <summary>Reserved. Unique with <see cref="ExternalProvider"/> when not null.</summary>
    public string? ExternalSubject { get; set; }

    public ICollection<AppUserRole> UserRoles { get; set; } = [];
}
