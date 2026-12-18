using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IReminderRepository"/>
public sealed class ReminderRepository : IReminderRepository
{
    private readonly MyMassFutureDbContext _db;

    public ReminderRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public Task<int> CountPendingAsync(Guid termId, DateTime reminderDayUtc, CancellationToken cancellationToken) =>
        Pending(termId, reminderDayUtc).CountAsync(cancellationToken);

    public async Task<IReadOnlyList<ReminderRecipient>> GetPendingAsync(Guid termId, DateTime reminderDayUtc, int take, CancellationToken cancellationToken) =>
        await Pending(termId, reminderDayUtc)
            .OrderBy(s => s.Id)
            .Take(take)
            .Select(s => new ReminderRecipient(
                s.Id, s.FirstName, s.PreferredName, s.Email, s.PreferredLanguage,
                !string.IsNullOrEmpty(s.Email)
                && !_db.NotificationPreferences.Any(p => p.StudentId == s.Id && p.Type == NotificationType.Deadline && !p.Email)))
            .ToListAsync(cancellationToken);

    public Task<DateTime?> GetLastSentAtAsync(CancellationToken cancellationToken) =>
        _db.Notifications.AsNoTracking()
            .Where(n => n.Type == NotificationType.Deadline && n.SentAt != null)
            .MaxAsync(n => n.SentAt, cancellationToken);

    public void AddNotification(Notification notification) => _db.Notifications.Add(notification);

    private IQueryable<Student> Pending(Guid termId, DateTime reminderDayUtc) =>
        _db.Students.AsNoTracking()
            .Where(s => s.IsActive && (s.LinkStatus == LinkStatus.LinkedByVerification || s.LinkStatus == LinkStatus.LinkedByDhe))
            .Where(s => _db.Offers.Any(o => o.StudentId == s.Id && o.TermId == termId
                && o.Status == OfferStatus.Available && o.OfferType == OfferType.DirectAdmission))
            .Where(s => !_db.Claims.Any(c => c.StudentId == s.Id && c.TermId == termId
                && (c.Status == ClaimStatus.Submitted || c.Status == ClaimStatus.Delivered || c.Status == ClaimStatus.Acknowledged)))
            .Where(s => !_db.Notifications.Any(n => n.StudentId == s.Id && n.Type == NotificationType.Deadline && n.ScheduledFor == reminderDayUtc));
}
