using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// What a service tells the audit trail about the current unit of work (03-business-rules.md section 11). The
/// DbContext writes an <c>AuditLog</c> row for every entity change automatically; a service adds the staff reason
/// and the explicit action entries (sign-in, link, unlock, view as student, export, resend). Everything is written
/// in the same <c>SaveChangesAsync</c> transaction, then cleared. Scoped: one per request.
/// </summary>
public interface IAuditContext
{
    /// <summary>The reason for the change, required for staff edits. Copied to every row of the next save.</summary>
    string? Reason { get; set; }

    /// <summary>Adds an explicit action entry, such as <c>Staff.Unlock</c> or <c>Link.Locked</c>, to the next save.</summary>
    void AddAction(string action, string entityName, Guid entityId, string? fieldName = null, string? oldValue = null, string? newValue = null);

    /// <summary>
    /// Who the next save is recorded as, when it is not the caller: an anonymous endpoint (sign-in, register, reset
    /// password) acts for the account it signs in or creates. Null means the caller from <c>ICurrentUser</c>.
    /// </summary>
    AuditActor? Actor { get; }

    /// <summary>Records the next save as <paramref name="actor"/> (audit rows and the CreatedById/UpdatedById stamps).</summary>
    void ActAs(AuditActor actor);

    /// <summary>The explicit entries waiting for the next save.</summary>
    IReadOnlyList<AuditActionEntry> PendingActions { get; }

    /// <summary>Called by the DbContext after a successful save.</summary>
    void Clear();
}

/// <summary>
/// The actor of a save made for an account on an anonymous endpoint. <see cref="ImpersonatedUserId"/> is the student's
/// account when the actor is a staff user starting or renewing an impersonation session.
/// </summary>
public sealed record AuditActor(ActorType ActorType, string ActorId, Guid? UserId, Guid? ImpersonatedUserId = null);

/// <summary>An explicit audit entry waiting to be saved.</summary>
public sealed record AuditActionEntry(string Action, string EntityName, Guid EntityId, string? FieldName, string? OldValue, string? NewValue);
