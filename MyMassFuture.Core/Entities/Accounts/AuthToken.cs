using MyMassFuture.Core.Auditing;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>A single-use token for email verification or password reset, stored as a SHA-256 hash only.</summary>
[NotAudited]
public class AuthToken : BaseEntity
{
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;

    public AuthTokenPurpose Purpose { get; set; }

    /// <summary>SHA-256 of the token. Unique.</summary>
    public string TokenHash { get; set; } = string.Empty;

    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
}
