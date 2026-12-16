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

/// <summary>
/// One email the app tried to send about a student (Student 360 Notification Log list). <c>ErrorMessage</c> is set when
/// the provider refused the send. The body is in <see cref="NotificationLogDetailDto"/>.
/// </summary>
public sealed record NotificationLogEntryDto(
    Guid Id,
    DateTime SentAt,
    NotificationChannel Channel,
    string To,
    string? RecipientName,
    string Subject,
    string? TemplateCode,
    string Provider,
    NotificationLogStatus Status,
    string? ErrorMessage);

/// <summary>
/// One logged email with its body, as sent. Single-use tokens in <c>BodyHtml</c> and <c>LinkUrl</c> are stored as
/// <c>hidden</c>, so staff never see a working link.
/// </summary>
public sealed record NotificationLogDetailDto(
    Guid Id,
    DateTime SentAt,
    NotificationChannel Channel,
    string To,
    string? RecipientName,
    string Subject,
    string? TemplateCode,
    string Provider,
    NotificationLogStatus Status,
    string? ErrorMessage,
    string? ProviderMessageId,
    string? LinkUrl,
    string BodyHtml);
