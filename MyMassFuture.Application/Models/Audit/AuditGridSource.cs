using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Models.Audit;

/// <summary>One audit log row as the Audit Log grid reads it (a no-tracking projection of <c>AuditLog</c>).</summary>
public sealed class AuditGridSource
{
    public Guid Id { get; init; }
    public DateTime OccurredAt { get; init; }
    public ActorType ActorType { get; init; }
    public string ActorId { get; init; } = string.Empty;
    public Guid? ActorUserId { get; init; }
    public string Action { get; init; } = string.Empty;
    public string EntityName { get; init; } = string.Empty;
    public Guid EntityId { get; init; }
    public string? FieldName { get; init; }
    public string? OldValue { get; init; }
    public string? NewValue { get; init; }
    public string? Reason { get; init; }
    public string CorrelationId { get; init; } = string.Empty;
}
