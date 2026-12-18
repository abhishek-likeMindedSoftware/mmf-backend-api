using MyMassFuture.Core.Auditing;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>
/// The who-did-what record. Insert-only: <c>MyMassFutureDbContext</c> rejects updates and deletes, and a SQL Server
/// trigger rejects them in the database too. Written automatically for every entity change, plus explicit action entries.
/// </summary>
[NotAudited]
public class AuditLog : BaseEntity
{
    public DateTime OccurredAt { get; set; }
    public ActorType ActorType { get; set; }

    /// <summary><c>student:{id}</c>, <c>guardian:{id}</c>, <c>staff:{userName}</c>, <c>institution:{userName}</c> or <c>system</c>, as it was at the time.</summary>
    public string ActorId { get; set; } = string.Empty;

    /// <summary>The AppUser behind the action (the staff user for a preview or impersonation token); null for the system.</summary>
    public Guid? ActorUserId { get; set; }

    /// <summary>The student's AppUser when the staff user in <see cref="ActorUserId"/> was impersonating them; null otherwise.</summary>
    public Guid? ImpersonatedUserId { get; set; }

    /// <summary><c>Student.Updated</c>, <c>Claim.Submitted</c>, <c>Link.Locked</c>, <c>Staff.Unlock</c>.</summary>
    public string Action { get; set; } = string.Empty;

    public string EntityName { get; set; } = string.Empty;
    public Guid EntityId { get; set; }
    public string? FieldName { get; set; }

    /// <summary>Masked for SASID and date of birth.</summary>
    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    /// <summary>Required for staff edits.</summary>
    public string? Reason { get; set; }

    /// <summary>One per request.</summary>
    public string CorrelationId { get; set; } = string.Empty;
}
