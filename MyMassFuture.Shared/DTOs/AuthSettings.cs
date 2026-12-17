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

    /// <summary>
    /// For a deployment whose front ends and API are on different sites (for example *.azurestaticapps.net and
    /// *.azurewebsites.net): the session cookies are sent SameSite=None and Partitioned instead of SameSite=Strict, so
    /// refresh keeps working. Off by default; turn it off once the apps and the API share a domain (MASTER_PLAN.md section 5.2).
    /// </summary>
    public bool CrossSiteCookies { get; set; }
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
/// <see cref="PickupDirectory"/> (Development and Demo); <c>SendGrid</c> sends it, using <see cref="SendGridSettings"/>.
/// </summary>
public sealed class EmailSettings : IValidatableObject
{
    public const string SectionName = "Email";
    public const string PickupProvider = "Pickup";
    public const string SendGridProvider = "SendGrid";

    [Required(ErrorMessage = "Email:Provider is missing.")]
    [RegularExpression("^(Pickup|SendGrid)$", ErrorMessage = "Email:Provider must be Pickup or SendGrid.")]
    public string Provider { get; set; } = string.Empty;

    /// <summary>Required for the Pickup provider. A relative path is under the API's content root.</summary>
    public string? PickupDirectory { get; set; }

    /// <summary>Pickup only; SendGrid uses <see cref="SendGridSettings.SenderEmail"/>.</summary>
    public string FromAddress { get; set; } = string.Empty;

    public string FromName { get; set; } = string.Empty;

    public bool UsesSendGrid => Provider == SendGridProvider;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!UsesSendGrid && (string.IsNullOrWhiteSpace(FromAddress) || !new EmailAddressAttribute().IsValid(FromAddress)))
        {
            yield return new ValidationResult("Email:FromAddress is missing or not an email address.", [nameof(FromAddress)]);
        }
    }
}

/// <summary>The <c>SendGrid</c> configuration section, needed when <c>Email:Provider</c> is SendGrid.</summary>
public sealed class SendGridSettings
{
    public const string SectionName = "SendGrid";

    public string ApiKey { get; set; } = string.Empty;
    public string SenderEmail { get; set; } = string.Empty;
    public string SenderName { get; set; } = "MyMassFuture";
}
