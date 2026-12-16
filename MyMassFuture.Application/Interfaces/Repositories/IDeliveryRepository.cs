using MyMassFuture.Application.Models.Deliveries;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.DTOs.Common;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>Deliveries of claims to the colleges and their attempts (DHE_CONSOLE_PLAN.md section 8.3, Deliveries). Saving is the service's job.</summary>
public interface IDeliveryRepository
{
    /// <summary>The Deliveries grid source (no tracking). The caller scopes it to a college.</summary>
    IQueryable<DeliveryGridSource> GridRows();

    /// <summary>The payload and the attempts of a delivery, or null when unknown.</summary>
    Task<DeliveryDetailView?> GetDetailAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The audit entries of the delivery and its attempts, newest first.</summary>
    Task<IReadOnlyList<AuditEntryDto>> GetHistoryAsync(Guid id, IReadOnlyCollection<Guid> attemptIds, int max, CancellationToken cancellationToken);

    /// <summary>The delivery, tracked, with its channel, college and claim (and the claim's college), ready to send or acknowledge; null when unknown.</summary>
    Task<Delivery?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The deliveries with these ids, tracked and loaded like <see cref="FindAsync"/>.</summary>
    Task<IReadOnlyList<Delivery>> FindManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>The college's active channel (no tracking), or null when it has none.</summary>
    Task<InstitutionChannel?> FindActiveChannelAsync(Guid institutionId, CancellationToken cancellationToken);

    /// <summary>The student columns a payload carries, or null when the student is unknown.</summary>
    Task<DeliveryStudentView?> GetStudentAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>
    /// Ids of deliveries waiting to be sent, oldest first, at most <paramref name="max"/>: Queued, or Failed with a next attempt
    /// due by <paramref name="now"/> (a delivery past its last allowed attempt has none).
    /// </summary>
    Task<IReadOnlyList<Guid>> DueIdsAsync(DateTime now, int max, CancellationToken cancellationToken);

    void Add(Delivery delivery);

    void AddAttempt(DeliveryAttempt attempt);
}
