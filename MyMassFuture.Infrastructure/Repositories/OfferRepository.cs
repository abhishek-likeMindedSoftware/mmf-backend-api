using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IOfferRepository"/>
public sealed class OfferRepository : IOfferRepository
{
    private static readonly List<ClaimStatus> ActiveStatuses = [ClaimStatus.Submitted, ClaimStatus.Delivered, ClaimStatus.Acknowledged];

    private readonly MyMassFutureDbContext _db;

    public OfferRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public Task<Term?> GetCurrentTermAsync(CancellationToken cancellationToken) =>
        _db.Terms.AsNoTracking()
            .OrderByDescending(t => t.IsCurrent).ThenByDescending(t => t.StartDate)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Offer>> GetStudentOffersAsync(Guid studentId, CancellationToken cancellationToken)
    {
        var offers = await _db.Offers.AsNoTracking()
            .Include(o => o.Institution)
            .Include(o => o.Program).ThenInclude(p => p!.InterestArea)
            .Include(o => o.Cost)
            .Include(o => o.AidItems)
            .Where(o => o.StudentId == studentId && o.Status != OfferStatus.Superseded && o.Status != OfferStatus.Withdrawn)
            .ToListAsync(cancellationToken);
        // One offer per college: the newest wins (a re-issued offer replaces the old one).
        return offers.GroupBy(o => o.InstitutionId).Select(g => g.OrderByDescending(o => o.IssuedAt).First()).ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, OfferStudentAction>> GetActionsAsync(Guid studentId, CancellationToken cancellationToken) =>
        (await _db.OfferStudentActions.AsNoTracking().Where(a => a.StudentId == studentId).ToListAsync(cancellationToken))
            .GroupBy(a => a.OfferId).ToDictionary(g => g.Key, g => g.First());

    public Task<OfferStudentAction?> FindActionAsync(Guid studentId, Guid offerId, CancellationToken cancellationToken) =>
        _db.OfferStudentActions.FirstOrDefaultAsync(a => a.StudentId == studentId && a.OfferId == offerId, cancellationToken);

    public void AddAction(OfferStudentAction action) => _db.OfferStudentActions.Add(action);

    public async Task<IReadOnlyList<Claim>> GetActiveClaimsAsync(Guid studentId, CancellationToken cancellationToken) =>
        await _db.Claims.AsNoTracking().Include(c => c.Institution)
            .Where(c => c.StudentId == studentId && ActiveStatuses.Contains(c.Status))
            .OrderBy(c => c.SubmittedAt).ToListAsync(cancellationToken);

    public async Task<int?> GetMaxActiveClaimsAsync(CancellationToken cancellationToken)
    {
        // A list, not FirstOrDefault: a saved null ("Many") must not read as "no settings row".
        var saved = await _db.ProgramSettings.AsNoTracking().OrderBy(s => s.CreatedAt).Select(s => s.MaxActiveClaims).Take(1).ToListAsync(cancellationToken);
        return saved.Count > 0 ? saved[0] : new ProgramSetting().MaxActiveClaims;
    }

    public async Task<(bool AllowClaimAfterWithdrawal, bool HasOpenClaim, bool HasWithdrawnClaim)> GetClaimAgainFactsAsync(
        Guid studentId, Guid termId, CancellationToken cancellationToken)
    {
        var allowed = await _db.ProgramSettings.AsNoTracking().OrderBy(s => s.CreatedAt)
            .Select(s => (bool?)s.AllowClaimAfterWithdrawal).FirstOrDefaultAsync(cancellationToken) ?? true;
        if (allowed) return (true, false, false);

        var statuses = await _db.Claims.AsNoTracking()
            .Where(c => c.StudentId == studentId && c.TermId == termId)
            .Select(c => c.Status).Distinct().ToListAsync(cancellationToken);
        return (false, statuses.Any(s => s != ClaimStatus.Withdrawn), statuses.Contains(ClaimStatus.Withdrawn));
    }

    public Task<Student?> GetStudentAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.Id == studentId, cancellationToken);

    public Task<StudentPreference?> GetPreferenceAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.StudentPreferences.AsNoTracking().Include(p => p.InterestAreas).FirstOrDefaultAsync(p => p.StudentId == studentId, cancellationToken);

    public Task<bool> HasViewEventSinceAsync(Guid studentId, Guid offerId, DateTime sinceUtc, CancellationToken cancellationToken) =>
        _db.ClaimEvents.AnyAsync(e => e.StudentId == studentId && e.OfferId == offerId && e.EventType == ClaimEventType.OfferViewed && e.OccurredAt >= sinceUtc, cancellationToken);

    public void AddEvent(ClaimEvent claimEvent) => _db.ClaimEvents.Add(claimEvent);

    public void AddThread(MessageThread thread) => _db.MessageThreads.Add(thread);

    public async Task<IReadOnlyList<Institution>> GetInstitutionsAsync(CancellationToken cancellationToken) =>
        await _db.Institutions.AsNoTracking()
            .Include(i => i.Programs.Where(p => p.IsActive)).ThenInclude(p => p.InterestArea)
            .Where(i => i.IsActive && i.IsParticipating)
            .OrderBy(i => i.Name)
            .ToListAsync(cancellationToken);

    public Task<AffordabilityPlan?> FindPlanAsync(Guid studentId, Guid offerId, CancellationToken cancellationToken) =>
        _db.AffordabilityPlans.FirstOrDefaultAsync(p => p.StudentId == studentId && p.OfferId == offerId, cancellationToken);

    public void AddPlan(AffordabilityPlan plan) => _db.AffordabilityPlans.Add(plan);
}
