using MyMassFuture.Application.Interfaces.Services;

namespace MyMassFuture.Infrastructure.Auditing;

/// <inheritdoc cref="IAuditContext"/>
public sealed class AuditContext : IAuditContext
{
    private readonly List<AuditActionEntry> _pending = [];

    public string? Reason { get; set; }

    public IReadOnlyList<AuditActionEntry> PendingActions => _pending;

    public AuditActor? Actor { get; private set; }

    public void ActAs(AuditActor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        Actor = actor;
    }

    public void AddAction(string action, string entityName, Guid entityId, string? fieldName = null, string? oldValue = null, string? newValue = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentException.ThrowIfNullOrWhiteSpace(entityName);
        _pending.Add(new AuditActionEntry(action, entityName, entityId, fieldName, oldValue, newValue));
    }

    public void Clear()
    {
        _pending.Clear();
        Reason = null;
        Actor = null;
    }
}
