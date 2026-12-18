using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.Profiles;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.DTOs.Common;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IReferenceRepository"/>
public sealed class ReferenceRepository : IReferenceRepository
{
    private const int SasidSuffixLength = 4;

    private readonly MyMassFutureDbContext _db;

    public ReferenceRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<InstitutionRef>> GetInstitutionsAsync(Guid? onlyInstitutionId, CancellationToken cancellationToken) =>
        await _db.Institutions.AsNoTracking()
            .Where(i => i.IsActive && (onlyInstitutionId == null || i.Id == onlyInstitutionId))
            .OrderBy(i => i.ShortName)
            .Select(i => new InstitutionRef(i.Code, i.ShortName, i.Slug, i.Segment))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<TermRef>> GetTermsAsync(CancellationToken cancellationToken) =>
        await _db.Terms.AsNoTracking()
            .OrderBy(t => t.StartDate)
            .Select(t => new TermRef(t.Code, t.Name))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ChoiceCategoryView>> GetChoiceCategoriesAsync(CancellationToken cancellationToken)
    {
        // One query: each active list with its active values (a list with no values yet has none).
        var rows = await _db.LookupCategories.AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ThenBy(c => c.Code)
            .Select(c => new
            {
                c.Code,
                c.Name,
                Choices = c.Values.Where(v => v.IsActive).OrderBy(v => v.SortOrder).ThenBy(v => v.Label)
                    .Select(v => new ChoiceView(v.Code, v.Label)).ToList(),
            })
            .ToListAsync(cancellationToken);
        return rows.Select(c => new ChoiceCategoryView(c.Code, c.Name, c.Choices)).ToList();
    }

    public async Task<IReadOnlyList<string>> GetAllowedUploadTypesAsync(CancellationToken cancellationToken)
    {
        var setting = await _db.ProgramSettings.AsNoTracking().Select(s => s.AllowedUploadTypes).FirstOrDefaultAsync(cancellationToken);
        return (setting ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => t.ToLowerInvariant())
            .ToList();
    }

    public Task<Guid?> FindTermIdAsync(string code, CancellationToken cancellationToken) =>
        _db.Terms.AsNoTracking().Where(t => t.Code == code).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(cancellationToken);

    public Task<Guid?> FindCurrentTermIdAsync(CancellationToken cancellationToken) =>
        _db.Terms.AsNoTracking().Where(t => t.IsCurrent).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(cancellationToken);

    public Task<Guid?> FindInstitutionIdAsync(string code, CancellationToken cancellationToken) =>
        _db.Institutions.AsNoTracking().Where(i => i.Code == code).Select(i => (Guid?)i.Id).FirstOrDefaultAsync(cancellationToken);

    public Task<HighSchoolRef?> FindActiveHighSchoolAsync(string deseOrgCode, CancellationToken cancellationToken) =>
        _db.HighSchools.AsNoTracking()
            .Where(h => h.IsActive && h.DeseOrgCode == deseOrgCode)
            .Select(h => new HighSchoolRef(h.Id, h.Name))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<StudentRef>> SearchStudentsAsync(string query, int max, CancellationToken cancellationToken)
    {
        var term = query.Trim();
        var digits = term.All(char.IsAsciiDigit) && term.Length >= SasidSuffixLength;
        var rows = await _db.Students.AsNoTracking()
            .Where(s => s.IsActive)
            .Where(s => digits
                ? s.Sasid.EndsWith(term)
                : s.LastName.Contains(term) || s.FirstName.Contains(term) || (s.PreferredName != null && s.PreferredName.Contains(term))
                    || (s.FirstName + " " + s.LastName).Contains(term))
            .OrderBy(s => s.LastName).ThenBy(s => s.FirstName)
            .Take(max)
            .Select(s => new { s.Id, s.FirstName, s.LastName, s.PreferredName, s.Sasid })
            .ToListAsync(cancellationToken);
        return rows
            .Select(s => new StudentRef(
                s.Id, $"{s.PreferredName ?? s.FirstName} {s.LastName}", s.LastName, s.FirstName,
                s.Sasid.Length >= SasidSuffixLength ? s.Sasid[^SasidSuffixLength..] : s.Sasid))
            .ToList();
    }
}
