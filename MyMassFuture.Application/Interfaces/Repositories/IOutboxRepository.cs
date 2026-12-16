using MyMassFuture.Application.Models.Demo;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>The demo outbox: copies of the emails and text messages the app sent in Development and Demo.</summary>
public interface IOutboxRepository
{
    /// <summary>The Outbox grid source (no tracking), with the student each message is about.</summary>
    IQueryable<OutboxGridSource> GridRows();

    /// <summary>One message, or null.</summary>
    Task<OutboxGridSource?> FindAsync(Guid id, CancellationToken cancellationToken);
}
