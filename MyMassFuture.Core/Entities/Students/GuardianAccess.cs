using MyMassFuture.Core.Auditing;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>A student's invitation to a guardian, and the permissions it grants.</summary>
public class GuardianAccess : BaseEntity
{
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    /// <summary>Null until the invite is accepted.</summary>
    public Guid? GuardianId { get; set; }
    public Guardian? Guardian { get; set; }

    public string InviteEmail { get; set; } = string.Empty;

    /// <summary>LookupValue (Relationship) code.</summary>
    public string RelationshipCode { get; set; } = string.Empty;

    public GuardianAccessStatus Status { get; set; } = GuardianAccessStatus.Invited;
    public bool CanSeeOffers { get; set; }
    public bool CanSeeClaimStatus { get; set; }
    public bool CanGetReminders { get; set; }

    /// <summary>SHA-256 of the invite token; the token itself is only in the email.</summary>
    [NotAudited]
    public string InviteTokenHash { get; set; } = string.Empty;

    public DateTime? InvitedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public DateTime? AcceptedAt { get; set; }
    public DateTime? RevokedAt { get; set; }

    /// <summary>The last time the guardian opened the secure link (null until the first time).</summary>
    public DateTime? LastOpenedAt { get; set; }
}
