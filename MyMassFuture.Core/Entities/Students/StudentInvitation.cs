using MyMassFuture.Core.Auditing;

namespace MyMassFuture.Core.Entities;

/// <summary>
/// A single-use link emailed to a student so they can create their account. It does not link the record: the student
/// then finds the record and answers the identity questions. Only the hash of the token is stored. A newer invitation
/// revokes the older one.
/// </summary>
[NotAudited]
public class StudentInvitation : BaseEntity
{
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    /// <summary>The address it was sent to; it becomes the account's email.</summary>
    public string Email { get; set; } = string.Empty;

    public string TokenHash { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public DateTime? AcceptedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
}
