using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IGuardianRepository"/>
public sealed class GuardianRepository : IGuardianRepository
{
    private readonly MyMassFutureDbContext _db;

    public GuardianRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public Task<List<GuardianAccess>> ListAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.GuardianAccesses.AsNoTracking().Include(a => a.Guardian)
            .Where(a => a.StudentId == studentId)
            .OrderByDescending(a => a.InvitedAt).ToListAsync(cancellationToken);

    public Task<GuardianAccess?> FindForStudentAsync(Guid studentId, Guid accessId, CancellationToken cancellationToken) =>
        _db.GuardianAccesses.Include(a => a.Guardian).FirstOrDefaultAsync(a => a.Id == accessId && a.StudentId == studentId, cancellationToken);

    public Task<GuardianAccess?> FindAsync(Guid accessId, CancellationToken cancellationToken) =>
        _db.GuardianAccesses.Include(a => a.Guardian).Include(a => a.Student).FirstOrDefaultAsync(a => a.Id == accessId, cancellationToken);

    public Task<GuardianAccess?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        _db.GuardianAccesses.Include(a => a.Guardian).Include(a => a.Student).FirstOrDefaultAsync(a => a.InviteTokenHash == tokenHash, cancellationToken);

    public Task<ConsentRequest?> FindRequestByTokenHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        _db.ConsentRequests
            .Include(r => r.Claim).Include(r => r.ConsentTemplate)
            .Include(r => r.GuardianAccess).ThenInclude(a => a.Guardian)
            .Include(r => r.GuardianAccess).ThenInclude(a => a.Student)
            .FirstOrDefaultAsync(r => r.TokenHash == tokenHash, cancellationToken);

    public Task<bool> HasLiveInviteAsync(Guid studentId, string email, CancellationToken cancellationToken) =>
        _db.GuardianAccesses.AnyAsync(a => a.StudentId == studentId && a.InviteEmail == email && a.Status != GuardianAccessStatus.Revoked, cancellationToken);

    public Task<GuardianAccess?> FindLiveByEmailAsync(Guid studentId, string email, CancellationToken cancellationToken) =>
        _db.GuardianAccesses.Include(a => a.Guardian)
            .FirstOrDefaultAsync(a => a.StudentId == studentId && a.InviteEmail == email && a.Status != GuardianAccessStatus.Revoked, cancellationToken);

    public Task<ConsentRequest?> FindRequestAsync(Guid claimId, Guid accessId, CancellationToken cancellationToken) =>
        _db.ConsentRequests
            .Include(r => r.ConsentTemplate)
            .Include(r => r.GuardianAccess).ThenInclude(a => a.Guardian)
            .Where(r => r.ClaimId == claimId && r.GuardianAccessId == accessId)
            .OrderByDescending(r => r.RequestedAt).FirstOrDefaultAsync(cancellationToken);

    public Task<List<ConsentRequest>> ListRequestsForClaimAsync(Guid claimId, CancellationToken cancellationToken) =>
        _db.ConsentRequests.Include(r => r.GuardianAccess).ThenInclude(a => a.Guardian)
            .Where(r => r.ClaimId == claimId).OrderByDescending(r => r.RequestedAt).ToListAsync(cancellationToken);

    public Task<List<ConsentRequest>> ListRequestsForStudentAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.ConsentRequests.AsNoTracking().Include(r => r.Claim).ThenInclude(c => c.Institution)
            .Include(r => r.GuardianAccess).ThenInclude(a => a.Guardian)
            .Where(r => r.Claim.StudentId == studentId).OrderByDescending(r => r.RequestedAt).ToListAsync(cancellationToken);

    public Task<ConsentTemplate?> GetPublishedConsentAsync(string code, CancellationToken cancellationToken) =>
        _db.ConsentTemplates.AsNoTracking().Where(t => t.Code == code && t.Status == PublishStatus.Published).OrderByDescending(t => t.Version).FirstOrDefaultAsync(cancellationToken);

    public void AddGuardian(Guardian guardian) => _db.Guardians.Add(guardian);
    public void AddAccess(GuardianAccess access) => _db.GuardianAccesses.Add(access);
    public void AddRequest(ConsentRequest request) => _db.ConsentRequests.Add(request);
    public void AddConsent(ClaimConsent consent) => _db.ClaimConsents.Add(consent);
    public void AddEvent(ClaimEvent claimEvent) => _db.ClaimEvents.Add(claimEvent);
    public void AddNotification(Notification notification) => _db.Notifications.Add(notification);
}
