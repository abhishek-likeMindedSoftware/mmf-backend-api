using System.ComponentModel.DataAnnotations;

namespace MyMassFuture.Shared.DTOs;

/// <summary>
/// The <c>Jwt</c> configuration section (MASTER_PLAN.md section 5.2). <see cref="Key"/> comes from user
/// secrets in development and the key vault in production, never from appsettings.json.
/// </summary>
public sealed class JwtSettings
{
    public const string SectionName = "Jwt";

    /// <summary>HMAC-SHA256 signing key, at least 32 characters.</summary>
    [Required(ErrorMessage = "Jwt:Key is missing. Set it with: dotnet user-secrets set \"Jwt:Key\" \"<at least 32 random characters>\" --project Backend/MyMassFuture.Api")]
    [MinLength(32, ErrorMessage = "Jwt:Key must be at least 32 characters.")]
    public string Key { get; set; } = string.Empty;

    [Required]
    public string Issuer { get; set; } = string.Empty;

    [Required]
    public string Audience { get; set; } = string.Empty;

    [Range(1, 120)]
    public int AccessTokenMinutes { get; set; } = 30;

    [Range(1, 30)]
    public int PortalRefreshTokenDays { get; set; } = 7;

    [Range(1, 72)]
    public int ConsoleRefreshTokenHours { get; set; } = 12;

    [Range(1, 30)]
    public int PreviewTokenMinutes { get; set; } = 5;

    /// <summary>How long a staff impersonation session lasts at most, from the moment the portal opens. Refresh never extends it.</summary>
    [Range(5, 120)]
    public int ImpersonationMinutes { get; set; } = 30;

    /// <summary>How long the single-use code that carries an impersonation from the console to the portal works.</summary>
    [Range(15, 300)]
    public int ImpersonationHandoffSeconds { get; set; } = 60;

    /// <summary>A retired refresh token still works this long, for a second tab (the axcces-manager grace period).</summary>
    [Range(0, 300)]
    public int RefreshGraceSeconds { get; set; } = 60;
}
