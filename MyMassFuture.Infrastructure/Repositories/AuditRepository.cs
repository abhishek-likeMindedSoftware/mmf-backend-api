using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.Audit;
using MyMassFuture.Infrastructure.Data;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IAuditRepository"/>
public sealed class AuditRepository : IAuditRepository
{
    private readonly MyMassFutureDbContext _db;

    public AuditRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public IQueryable<AuditGridSource> GridRows() =>
        _db.AuditLogs.AsNoTracking()
            .Select(a => new AuditGridSource
            {
                Id = a.Id,
                OccurredAt = a.OccurredAt,
                ActorType = a.ActorType,
                ActorId = a.ActorId,
                ActorUserId = a.ActorUserId,
                Action = a.Action,
                EntityName = a.EntityName,
                EntityId = a.EntityId,
                FieldName = a.FieldName,
                OldValue = a.OldValue,
                NewValue = a.NewValue,
                Reason = a.Reason,
                CorrelationId = a.CorrelationId,
            });
}
