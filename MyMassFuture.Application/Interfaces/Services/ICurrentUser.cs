using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// The caller, read from the access token (MASTER_PLAN.md section 5.4). Services take scope from here,
/// never from the URL. Outside an HTTP request (jobs, the seed loader) the caller is <c>system</c>.
/// </summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    /// <summary>The AppUser id (<c>sub</c>).</summary>
    Guid? UserId { get; }

    string? UserName { get; }
    string? Email { get; }
    IReadOnlyCollection<string> Roles { get; }

    /// <summary><c>portal</c> or <c>console</c>.</summary>
    string? App { get; }

    /// <summary>The refresh-token session (<c>sid</c>).</summary>
    Guid? SessionId { get; }

    Guid? StudentId { get; }
    Guid? GuardianId { get; }

    /// <summary>The guardian invitation behind a family session (<c>access_id</c>); null for everyone else.</summary>
    Guid? GuardianAccessId { get; }
    Guid? InstitutionId { get; }

    /// <summary>True for a staff "View as student" token. Such a caller may only read.</summary>
    bool IsPreview { get; }

    /// <summary>
    /// True for a staff "Impersonate" token: <see cref="UserId"/> and the scope ids are the student's account, the actor is
    /// the staff user (<see cref="ImpersonatorId"/>). Claim, withdraw, change selection and change password are refused.
    /// </summary>
    bool IsImpersonating { get; }

    /// <summary>The staff user's AppUser id behind an impersonation token; null otherwise.</summary>
    Guid? ImpersonatorId { get; }

    /// <summary>The real person, stamped in <c>CreatedById</c>, <c>UpdatedById</c> and <c>AuditLog.ActorUserId</c>: the impersonating staff user, else <see cref="UserId"/>.</summary>
    Guid? AuditUserId { get; }

    ActorType ActorType { get; }

    /// <summary><c>student:{id}</c>, <c>guardian:{id}</c>, <c>staff:{userName}</c>, <c>institution:{userName}</c> or <c>system</c>.</summary>
    string ActorId { get; }

    /// <summary>The request's correlation id, written to <c>AuditLog.CorrelationId</c>. Null outside a request.</summary>
    string? CorrelationId { get; }

    /// <summary>The caller's IP address; stored only as a hash (refresh tokens, link attempts). Null outside a request.</summary>
    string? IpAddress { get; }

    bool IsInRole(string role);
}
