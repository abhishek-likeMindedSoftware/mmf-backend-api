using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>Distinct-student counts for the console badges. Counted in SQL; no rows are loaded.</summary>
public interface IAttentionRepository
{
    /// <summary>Students with at least one message that staff have not read. <paramref name="institutionScope"/> limits it to one college's threads.</summary>
    Task<int> CountStudentsWithUnreadMessagesAsync(Guid? institutionScope, CancellationToken cancellationToken);

    /// <summary>Students with a delivery in <paramref name="status"/>. <paramref name="institutionScope"/> limits it to one college.</summary>
    Task<int> CountStudentsWithDeliveriesAsync(DeliveryStatus status, Guid? institutionScope, CancellationToken cancellationToken);

    /// <summary>Students with an uploaded document that no one has reviewed. <paramref name="institutionScope"/> limits it to one college's requests.</summary>
    Task<int> CountStudentsWithDocumentsToReviewAsync(Guid? institutionScope, CancellationToken cancellationToken);
}
