using MyMassFuture.Core.Auditing;

namespace MyMassFuture.Core.Entities;

/// <summary>
/// A rotating refresh token, stored as a SHA-256 hash only. Sign-in and refresh are audited as explicit actions,
/// so the token rows themselves are not audited.
/// </summary>
[NotAudited]
public class RefreshToken : BaseEntity
{
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;

    /// <summary>Shared by every token in one sign-in session.</summary>
    public Guid SessionId { get; set; }

    /// <summary>SHA-256 of the token. Unique.</summary>
    public string TokenHash { get; set; } = string.Empty;

    /// <summary><c>portal</c> or <c>console</c>.</summary>
    public string App { get; set; } = string.Empty;

    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }

    /// <summary>The rotation chain; reuse of a replaced token revokes the session.</summary>
    public string? ReplacedByTokenHash { get; set; }

    public string? CreatedByIpHash { get; set; }

    /// <summary>
    /// The staff user of an impersonation session; <see cref="UserId"/> is the student's account. Rotation keeps it and
    /// keeps <see cref="ExpiresAt"/>, so the session ends at the time set when it started.
    /// </summary>
    public Guid? ImpersonatorUserId { get; set; }
    public AppUser? ImpersonatorUser { get; set; }
}
