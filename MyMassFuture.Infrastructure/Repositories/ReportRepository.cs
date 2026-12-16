using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.Reports;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IReportRepository"/>
public sealed class ReportRepository : IReportRepository
{
    private readonly MyMassFutureDbContext _db;

    public ReportRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public async Task<ParticipationView> GetParticipationAsync(
        Guid termId, IReadOnlyCollection<OfferStatus> inactiveOffers, IReadOnlyCollection<ClaimStatus> submitted, CancellationToken cancellationToken)
    {
        // Lists, not arrays: EF Core 9 translates List.Contains (see OverviewRepository).
        var inactive = inactiveOffers.ToList();
        var submittedList = submitted.ToList();
        var offers = _db.Offers.Where(o => o.TermId == termId && !inactive.Contains(o.Status));
        var claims = _db.Claims.Where(c => c.TermId == termId);
        var students = _db.Students.AsNoTracking().Where(s => offers.Any(o => o.StudentId == s.Id));

        // Three grouped queries: SQL Server cannot count a subquery inside an aggregate, so the claim tests stay in the WHERE.
        var byLink = await students
            .GroupBy(s => new { s.HighSchool.District, s.LinkStatus })
            .Select(g => new DistrictLinkCount(g.Key.District, g.Key.LinkStatus, g.Count()))
            .ToListAsync(cancellationToken);
        var started = await students
            .Where(s => claims.Any(c => c.StudentId == s.Id))
            .GroupBy(s => s.HighSchool.District)
            .Select(g => new DistrictCount(g.Key, g.Count()))
            .ToListAsync(cancellationToken);
        var claimed = await students
            .Where(s => claims.Any(c => c.StudentId == s.Id && submittedList.Contains(c.Status)))
            .GroupBy(s => s.HighSchool.District)
            .Select(g => new DistrictCount(g.Key, g.Count()))
            .ToListAsync(cancellationToken);
        return new ParticipationView(byLink, started, claimed);
    }

    public async Task<IReadOnlyList<InstitutionOfferCount>> GetOffersByInstitutionAsync(Guid termId, ReportScope scope, CancellationToken cancellationToken) =>
        await Scoped(_db.Offers.AsNoTracking().Where(o => o.TermId == termId), scope)
            .GroupBy(o => new { o.Institution.Code, o.Status })
            .Select(g => new InstitutionOfferCount(g.Key.Code, g.Key.Status, g.Count()))
            .ToListAsync(cancellationToken);

    public async Task<ClaimsActivityView> GetClaimsActivityAsync(DateTime fromUtc, DateTime toUtc, ReportScope scope, CancellationToken cancellationToken)
    {
        var claims = Scoped(_db.Claims.AsNoTracking(), scope);

        // Grouped by UTC date and hour (at most 24 rows a day); the service maps the hours to Eastern dates.
        var submitted = await claims
            .Where(c => c.SubmittedAt != null && c.SubmittedAt >= fromUtc && c.SubmittedAt <= toUtc)
            .GroupBy(c => new { Day = c.SubmittedAt!.Value.Date, c.SubmittedAt.Value.Hour })
            .Select(g => new { g.Key.Day, g.Key.Hour, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var withdrawn = await claims
            .Where(c => c.WithdrawnAt != null && c.WithdrawnAt >= fromUtc && c.WithdrawnAt <= toUtc)
            .GroupBy(c => new { Day = c.WithdrawnAt!.Value.Date, c.WithdrawnAt.Value.Hour })
            .Select(g => new { g.Key.Day, g.Key.Hour, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return new ClaimsActivityView(
            submitted.Select(h => new HourCount(Hour(h.Day, h.Hour), h.Count)).ToList(),
            withdrawn.Select(h => new HourCount(Hour(h.Day, h.Hour), h.Count)).ToList());
    }

    public async Task<InstitutionActivityView> GetInstitutionActivityAsync(
        Guid termId, DateTime? fromUtc, DateTime? toUtc, ReportScope scope, CancellationToken cancellationToken)
    {
        var claims = Scoped(_db.Claims.AsNoTracking().Where(c => c.TermId == termId && c.SubmittedAt != null), scope);
        if (fromUtc is { } from) claims = claims.Where(c => c.SubmittedAt >= from);
        if (toUtc is { } to) claims = claims.Where(c => c.SubmittedAt <= to);

        var byStatus = await claims
            .GroupBy(c => new { c.Institution.Code, c.Status })
            .Select(g => new InstitutionClaimCount(g.Key.Code, g.Key.Status, g.Count()))
            .ToListAsync(cancellationToken);
        var failed = await _db.Deliveries.AsNoTracking()
            .Where(d => d.Status == DeliveryStatus.Failed && claims.Any(c => c.Id == d.ClaimId))
            .GroupBy(d => d.Institution.Code)
            .Select(g => new InstitutionCount(g.Key, g.Count()))
            .ToListAsync(cancellationToken);
        return new InstitutionActivityView(byStatus, failed);
    }

    public async Task<IReadOnlyList<OfferFileReportRow>> GetOfferFilesAsync(Guid termId, OfferFileStatus? status, CancellationToken cancellationToken)
    {
        var files = _db.OfferFiles.AsNoTracking().Where(f => f.TermId == termId);
        if (status is { } wanted) files = files.Where(f => f.Status == wanted);
        return await files
            .OrderByDescending(f => f.Version)
            .Select(f => new OfferFileReportRow(
                f.Version, f.FileName, f.Status, f.IsCurrent, f.ReceivedAt, f.TotalRows, f.ValidRows, f.ErrorRows, f.DuplicateRows,
                f.PublishedAt, f.OffersCreated, f.OffersUpdated, f.OffersSuperseded, f.UploadedByUserName))
            .ToListAsync(cancellationToken);
    }

    public async Task<WorkItemAgingView> GetWorkItemAgingAsync(DateOnly today, DateTime resolvedFromUtc, CancellationToken cancellationToken)
    {
        var open = await _db.WorkQueueItems.AsNoTracking()
            .Where(w => w.Status != WorkItemStatus.Resolved)
            .GroupBy(w => new { w.Type, Day = w.CreatedAt.Date, w.CreatedAt.Hour, Overdue = w.DueDate < today, High = w.Priority == Priority.High })
            .Select(g => new { g.Key.Type, g.Key.Day, g.Key.Hour, g.Key.Overdue, g.Key.High, Count = g.Count() })
            .ToListAsync(cancellationToken);

        // Bounded by the window: the items resolved in the last weeks, three narrow columns each.
        var resolved = await _db.WorkQueueItems.AsNoTracking()
            .Where(w => w.Status == WorkItemStatus.Resolved && w.ResolvedAt != null && w.ResolvedAt >= resolvedFromUtc)
            .Select(w => new ResolvedWorkItem(w.Type, w.CreatedAt, w.ResolvedAt!.Value))
            .ToListAsync(cancellationToken);

        return new WorkItemAgingView(
            open.Select(o => new OpenWorkItemCount(o.Type, Hour(o.Day, o.Hour), o.Overdue, o.High, o.Count)).ToList(),
            resolved);
    }

    private static DateTime Hour(DateTime day, int hour) => DateTime.SpecifyKind(day.AddHours(hour), DateTimeKind.Utc);

    private static IQueryable<Offer> Scoped(IQueryable<Offer> offers, ReportScope scope)
    {
        if (scope.InstitutionId is { } college) offers = offers.Where(o => o.InstitutionId == college);
        if (scope.Segment is { } segment) offers = offers.Where(o => o.Institution.Segment == segment);
        return offers;
    }

    private static IQueryable<Claim> Scoped(IQueryable<Claim> claims, ReportScope scope)
    {
        if (scope.InstitutionId is { } college) claims = claims.Where(c => c.InstitutionId == college);
        if (scope.Segment is { } segment) claims = claims.Where(c => c.Institution.Segment == segment);
        return claims;
    }
}
