using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.DTOs.Public;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IPublicRepository"/>
public sealed class PublicRepository : IPublicRepository
{
    private readonly MyMassFutureDbContext _db;

    public PublicRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public Task<ContentBlockDto?> GetPublishedBlockAsync(string key, string language, CancellationToken cancellationToken) =>
        _db.ContentBlocks.AsNoTracking()
            .Where(b => b.Key == key && b.Language == language && b.Status == PublishStatus.Published)
            .Select(b => new ContentBlockDto(b.Key, b.Language, b.Title, b.BodyMarkdown, b.Version))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<TermDto?> GetCurrentTermAsync(CancellationToken cancellationToken) =>
        _db.Terms.AsNoTracking()
            .OrderByDescending(t => t.IsCurrent).ThenByDescending(t => t.StartDate)
            .Select(t => new TermDto(t.Code, t.Name, t.StartDate, t.ClaimWindowOpensAt, t.ClaimDeadlineAt, t.ChangeSelectionDeadlineAt))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<LandingSegmentDto>> GetLandingSegmentsAsync(CancellationToken cancellationToken)
    {
        var rows = await _db.Institutions.AsNoTracking()
            .Where(i => i.IsActive && i.IsParticipating)
            .OrderBy(i => i.ShortName)
            .Select(i => new { i.Segment, i.Slug, i.ShortName, i.City, i.Latitude, i.Longitude, i.ImageUrl })
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(r => r.Segment)
            .OrderBy(g => g.Key)
            .Select(g => new LandingSegmentDto(
                g.Key, g.Select(r => new LandingInstitutionDto(r.Slug, r.ShortName, r.City, r.Latitude, r.Longitude, r.ImageUrl)).ToList()))
            .ToList();
    }

    public Task<SupportDto?> GetSupportAsync(CancellationToken cancellationToken) =>
        _db.ProgramSettings.AsNoTracking()
            .Select(s => new SupportDto(s.SupportPhone, s.SupportEmail))
            .FirstOrDefaultAsync(cancellationToken);
}
