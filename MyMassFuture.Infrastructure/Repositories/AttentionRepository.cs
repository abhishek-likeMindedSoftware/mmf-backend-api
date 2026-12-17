using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IAttentionRepository"/>
public sealed class AttentionRepository : IAttentionRepository
{
    private readonly MyMassFutureDbContext _db;

    public AttentionRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public Task<int> CountStudentsWithUnreadMessagesAsync(Guid? institutionScope, CancellationToken cancellationToken) =>
        _db.Messages.AsNoTracking()
            .Where(m => m.SenderType == ActorType.Student && m.ReadByStaffAt == null)
            .Where(m => institutionScope == null || m.Thread.InstitutionId == institutionScope)
            .Select(m => m.Thread.StudentId)
            .Distinct()
            .CountAsync(cancellationToken);

    public Task<int> CountStudentsWithDeliveriesAsync(DeliveryStatus status, Guid? institutionScope, CancellationToken cancellationToken) =>
        _db.Deliveries.AsNoTracking()
            .Where(d => d.Status == status)
            .Where(d => institutionScope == null || d.InstitutionId == institutionScope)
            .Select(d => d.Claim.StudentId)
            .Distinct()
            .CountAsync(cancellationToken);

    public Task<int> CountStudentsWithDocumentsToReviewAsync(Guid? institutionScope, CancellationToken cancellationToken) =>
        _db.DocumentRequests.AsNoTracking()
            .Where(r => r.Status == DocumentRequestStatus.Uploaded)
            .Where(r => institutionScope == null || r.InstitutionId == institutionScope)
            .Select(r => r.StudentId)
            .Distinct()
            .CountAsync(cancellationToken);
}
