using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.Overview;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IOverviewRepository"/>
public sealed class OverviewRepository : IOverviewRepository
{
    private readonly MyMassFutureDbContext _db;

    public OverviewRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public Task<OverviewTermView?> FindTermAsync(string? code, CancellationToken cancellationToken)
    {
        var terms = _db.Terms.AsNoTracking();
        terms = string.IsNullOrEmpty(code) ? terms.Where(t => t.IsCurrent) : terms.Where(t => t.Code == code);
        return terms
            .OrderBy(t => t.Code)
            .Select(t => new OverviewTermView(t.Id, t.Code, t.Name))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<OverviewFiguresView> GetFiguresAsync(
        Guid termId,
        Guid? institutionId,
        IReadOnlyCollection<OfferStatus> inactiveOfferStatuses,
        IReadOnlyCollection<ClaimStatus> submittedClaimStatuses,
        DateTime submittedFromUtc,
        CancellationToken cancellationToken)
    {
        // Lists, not arrays: EF Core 9 translates List.Contains, while C# 14 binds array.Contains to a span overload it cannot.
        var inactive = inactiveOfferStatuses.ToList();
        var submitted = submittedClaimStatuses.ToList();

        var offers = _db.Offers.Where(o => o.TermId == termId && !inactive.Contains(o.Status));
        var claims = _db.Claims.AsNoTracking().Where(c => c.TermId == termId);
        if (institutionId is { } college)
        {
            offers = offers.Where(o => o.InstitutionId == college);
            claims = claims.Where(c => c.InstitutionId == college);
        }

        // Students with an offer, by link status: one grouped query (EXISTS in the WHERE, so no rows are loaded).
        var students = await _db.Students.AsNoTracking()
            .Where(s => offers.Any(o => o.StudentId == s.Id))
            .GroupBy(s => s.LinkStatus)
            .Select(g => new OverviewLinkStatusCount(g.Key, g.Count()))
            .ToListAsync(cancellationToken);

        // The funnel counts students, not claims: a student who withdrew and claimed again counts once.
        var withClaim = await claims.Select(c => c.StudentId).Distinct().CountAsync(cancellationToken);
        var withSubmitted = await claims.Where(c => submitted.Contains(c.Status)).Select(c => c.StudentId).Distinct().CountAsync(cancellationToken);

        var byStatus = await claims
            .GroupBy(c => new { c.Status, c.Institution.Segment })
            .Select(g => new OverviewClaimCount(g.Key.Status, g.Key.Segment, g.Count()))
            .ToListAsync(cancellationToken);

        // Grouped by UTC date and hour (at most 24 rows a day); the service maps the hours to Eastern dates.
        var hours = await claims
            .Where(c => c.SubmittedAt != null && c.SubmittedAt >= submittedFromUtc && submitted.Contains(c.Status))
            .GroupBy(c => new { Day = c.SubmittedAt!.Value.Date, c.SubmittedAt.Value.Hour })
            .Select(g => new { g.Key.Day, g.Key.Hour, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return new OverviewFiguresView(
            students,
            withClaim,
            withSubmitted,
            byStatus,
            hours.Select(h => new OverviewSubmittedHour(DateTime.SpecifyKind(h.Day.AddHours(h.Hour), DateTimeKind.Utc), h.Count)).ToList());
    }

    public async Task<OverviewInstitutionActionsView> GetInstitutionActionsAsync(Guid institutionId, CancellationToken cancellationToken)
    {
        var delivered = await _db.Deliveries.AsNoTracking()
            .CountAsync(d => d.InstitutionId == institutionId && d.Status == DeliveryStatus.Delivered, cancellationToken);
        var documents = await _db.DocumentRequests.AsNoTracking()
            .CountAsync(r => r.InstitutionId == institutionId && r.Status == DocumentRequestStatus.Uploaded, cancellationToken);
        return new OverviewInstitutionActionsView(delivered, documents);
    }
}
