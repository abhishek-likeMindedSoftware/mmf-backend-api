using MyMassFuture.Core.Entities;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>A student who has not claimed a spot and is due a deadline reminder. <paramref name="EmailOn"/> is false without an address or when the student turned deadline emails off.</summary>
public sealed record ReminderRecipient(Guid StudentId, string FirstName, string? PreferredName, string? Email, string PreferredLanguage, bool EmailOn);

/// <summary>Finds the students due a deadline reminder and when one was last sent. Saving is the service's job (<c>IUnitOfWork</c>).</summary>
public interface IReminderRepository
{
    /// <summary>
    /// Linked, active students with an available direct admission offer in the term, no submitted claim, and no deadline reminder yet for
    /// <paramref name="reminderDayUtc"/> (the start of today in Eastern Time, kept in <c>Notification.ScheduledFor</c>).
    /// </summary>
    Task<int> CountPendingAsync(Guid termId, DateTime reminderDayUtc, CancellationToken cancellationToken);

    /// <summary>The same students as <see cref="CountPendingAsync"/>, at most <paramref name="take"/>, in a fixed order so the next run continues where this one stopped.</summary>
    Task<IReadOnlyList<ReminderRecipient>> GetPendingAsync(Guid termId, DateTime reminderDayUtc, int take, CancellationToken cancellationToken);

    /// <summary>When the newest deadline reminder was sent, or null.</summary>
    Task<DateTime?> GetLastSentAtAsync(CancellationToken cancellationToken);

    void AddNotification(Notification notification);
}
