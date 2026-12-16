using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.Students;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="ICorrectionRepository"/>
public sealed class CorrectionRepository : ICorrectionRepository
{
    private const int SasidSuffixLength = 4;

    private readonly MyMassFutureDbContext _db;

    public CorrectionRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public IQueryable<CorrectionGridSource> GridRows() =>
        _db.ProfileChangeRequests.AsNoTracking().Select(r => new CorrectionGridSource
        {
            Id = r.Id,
            StudentId = r.StudentId,
            StudentFirstName = r.Student.FirstName,
            StudentLastName = r.Student.LastName,
            StudentPreferredName = r.Student.PreferredName,
            Sasid = r.Student.Sasid,
            SasidLast4 = r.Student.Sasid.Length > SasidSuffixLength
                ? r.Student.Sasid.Substring(r.Student.Sasid.Length - SasidSuffixLength)
                : r.Student.Sasid,
            FieldName = r.FieldName,
            CurrentValue = r.CurrentValue,
            RequestedValue = r.RequestedValue,
            Reason = r.Reason,
            SupportingDocumentId = r.SupportingDocumentId,
            SupportingDocumentName = r.SupportingDocument == null ? null : r.SupportingDocument.FileName,
            HasDocument = r.SupportingDocumentId != null,
            Status = r.Status,
            SubmittedAt = r.CreatedAt,
            ReviewedBy = r.ReviewedByUserName == null ? null
                : _db.AppUsers.IgnoreQueryFilters().Where(u => u.UserName == r.ReviewedByUserName).Select(u => u.DisplayName).FirstOrDefault()
                  ?? r.ReviewedByUserName,
            ReviewedAt = r.ReviewedAt,
            ResolutionNote = r.ResolutionNote,
            WorkItemId = r.WorkQueueItemId,
            WorkItemNumber = r.WorkQueueItem == null ? null : r.WorkQueueItem.Number,
        });

    public Task<ProfileChangeRequest?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        _db.ProfileChangeRequests
            .Include(r => r.Student).ThenInclude(s => s.HighSchool)
            .Include(r => r.WorkQueueItem)
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<Guid?> FindActiveHighSchoolIdAsync(string nameOrCode, CancellationToken cancellationToken)
    {
        // Names are compared through the column's collation (case-insensitive on SQL Server); ToUpper keeps SQLite the same.
        var value = nameOrCode.Trim().ToUpperInvariant();
        return await _db.HighSchools.AsNoTracking()
            .Where(h => h.IsActive && (h.Name.ToUpper() == value || h.DeseOrgCode.ToUpper() == value))
            .OrderBy(h => h.Name)
            .Select(h => (Guid?)h.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
