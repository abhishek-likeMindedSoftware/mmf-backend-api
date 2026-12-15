using MyMassFuture.Core.Auditing;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>
/// A student's request that a guardian consent to one claim (E22). The consent covers that claim only. The guardian
/// reaches it by a secure link whose token is kept as a hash.
/// </summary>
public class ConsentRequest : BaseEntity
{
    public Guid ClaimId { get; set; }
    public Claim Claim { get; set; } = null!;

    public Guid GuardianAccessId { get; set; }
    public GuardianAccess GuardianAccess { get; set; } = null!;

    /// <summary>The consent wording and version shown to the guardian and recorded when they agree.</summary>
    public Guid ConsentTemplateId { get; set; }
    public ConsentTemplate ConsentTemplate { get; set; } = null!;
    public int TemplateVersion { get; set; }

    public ConsentRequestStatus Status { get; set; } = ConsentRequestStatus.Requested;

    /// <summary>SHA-256 of the link token; the token itself is only in the link.</summary>
    [NotAudited]
    public string TokenHash { get; set; } = string.Empty;

    public DateTime RequestedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RespondedAt { get; set; }

    /// <summary>What the guardian typed as their signature when they agreed.</summary>
    public string? TypedName { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
}
