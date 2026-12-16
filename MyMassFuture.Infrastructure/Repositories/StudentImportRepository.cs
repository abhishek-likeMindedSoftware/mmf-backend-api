using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IStudentImportRepository"/>
public sealed class StudentImportRepository : IStudentImportRepository
{
    private readonly MyMassFutureDbContext _db;

    public StudentImportRepository(MyMassFutureDbContext db) => _db = db;

    public async Task<Dictionary<string, Guid>> FindHighSchoolIdsAsync(IReadOnlyCollection<string> deseOrgCodes, CancellationToken cancellationToken) =>
        (await _db.HighSchools.AsNoTracking()
            .Where(h => h.IsActive && deseOrgCodes.Contains(h.DeseOrgCode))
            .Select(h => new { h.DeseOrgCode, h.Id })
            .ToListAsync(cancellationToken))
        .ToDictionary(h => h.DeseOrgCode, h => h.Id, StringComparer.OrdinalIgnoreCase);

    public async Task<List<(Guid StudentId, string DeseRecordId)>> FindDeseRecordOwnersAsync(
        IReadOnlyCollection<string> keys, CancellationToken cancellationToken) =>
        (await _db.Students.AsNoTracking()
            .Where(s => s.DeseRecordId != null && keys.Contains(s.DeseRecordId))
            .Select(s => new { s.Id, s.DeseRecordId })
            .ToListAsync(cancellationToken))
        .Select(s => (s.Id, s.DeseRecordId!))
        .ToList();

    public void Add(Student student) => _db.Students.Add(student);
}
