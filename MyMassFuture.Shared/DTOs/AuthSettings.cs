using System.ComponentModel.DataAnnotations;

namespace MyMassFuture.Shared.DTOs;

/// <summary>The <c>Auth</c> configuration section (MASTER_PLAN.md section 5.1).</summary>
public sealed class AuthSettings
{
    public const string SectionName = "Auth";

    /// <summary>Failed passwords in a row that lock sign-in.</summary>
    [Range(1, 50)]
    public int MaxFailedLogins { get; set; } = 5;

    [Range(1, 1440)]
    public int LockoutMinutes { get; set; } = 15;

    [Range(1, 168)]
    public int EmailVerificationHours { get; set; } = 24;

    [Range(5, 1440)]
    public int PasswordResetMinutes { get; set; } = 60;
}

/// <summary>
/// The <c>Apps</c> configuration section: the front-end addresses that emailed links open. No defaults, so a
/// misconfigured environment fails at start instead of sending broken links.
/// </summary>
public sealed class AppLinkSettings
{
    public const string SectionName = "Apps";

    [Required(ErrorMessage = "Apps:PortalUrl is missing.")]
    [Url]
    public string PortalUrl { get; set; } = string.Empty;

    [Required(ErrorMessage = "Apps:ConsoleUrl is missing.")]
    [Url]
    public string ConsoleUrl { get; set; } = string.Empty;
}

/// <summary>The <c>Demo</c> configuration section. Persona sign-in also needs the Development or Demo environment.</summary>
public sealed class DemoSettings
{
    public const string SectionName = "Demo";

    public bool Enabled { get; set; }
}

/// <summary>
/// The <c>Email</c> configuration section. <c>Pickup</c> writes each email as an .eml file to
/// <see cref="PickupDirectory"/> (Development and Demo). The SendGrid provider and the captured console outbox
/// come with notifications in task B12.
/// </summary>
public sealed class EmailSettings
{
    public const string SectionName = "Email";
    public const string PickupProvider = "Pickup";

    [Required(ErrorMessage = "Email:Provider is missing.")]
    [RegularExpression("^Pickup$", ErrorMessage = "Email:Provider must be Pickup until the SendGrid provider is added (B12).")]
    public string Provider { get; set; } = string.Empty;

    /// <summary>Required for the Pickup provider. A relative path is under the API's content root.</summary>
    public string? PickupDirectory { get; set; }

    [Required(ErrorMessage = "Email:FromAddress is missing.")]
    [EmailAddress]
    public string FromAddress { get; set; } = string.Empty;

    [Required]
    public string FromName { get; set; } = string.Empty;
}
