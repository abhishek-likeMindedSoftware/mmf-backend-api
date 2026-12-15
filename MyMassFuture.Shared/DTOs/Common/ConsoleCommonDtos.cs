using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Common;

/// <summary>A staff reason, 10 to 500 characters, kept in the audit log.</summary>
public sealed record ReasonRequest(string Reason);

/// <summary>Whether an action is open to the caller, and why not (DHE_CONSOLE_PLAN.md section 8.2).</summary>
public sealed record ActionStateDto(string Action, bool Allowed, string? Reason);

/// <summary>A console user by id and display name (assignees, pickers).</summary>
public sealed record UserRef(Guid UserId, string DisplayName);

/// <summary>A term by code and name.</summary>
public sealed record TermRef(string Code, string Name);

/// <summary>A student for pickers: up to 10 by name or SASID.</summary>
public sealed record StudentRef(Guid StudentId, string DisplayName, string LastName, string FirstName, string SasidLast4);

/// <summary>One audit log row (DHE_CONSOLE_PLAN.md section 8.2).</summary>
public sealed record AuditEntryDto(
    Guid Id,
    DateTime OccurredAt,
    ActorType ActorType,
    string ActorId,
    string Action,
    string EntityName,
    Guid EntityId,
    string? FieldName,
    string? OldValue,
    string? NewValue,
    string? Reason,
    string CorrelationId);
