using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.OfferFiles;
using MyMassFuture.Application.Services.OfferFiles;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IOfferFileRepository"/>
public sealed class OfferFileRepository : IOfferFileRepository
{
    private const int SasidSuffixLength = 4;
    private const string StatusField = nameof(OfferFile.Status);

    private readonly MyMassFutureDbContext _db;

    public OfferFileRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public IQueryable<OfferFileGridSource> GridRows() =>
        _db.OfferFiles.AsNoTracking().Select(f => new OfferFileGridSource
        {
            Id = f.Id,
            FileName = f.FileName,
            Version = f.Version,
            TermId = f.TermId,
            TermCode = f.Term.Code,
            TermName = f.Term.Name,
            Status = f.Status,
            IsCurrent = f.IsCurrent,
            TotalRows = f.TotalRows,
            ValidRows = f.ValidRows,
            ErrorRows = f.ErrorRows,
            DuplicateRows = f.DuplicateRows,
            UploadedBy = _db.AppUsers.Where(u => u.UserName == f.UploadedByUserName).Select(u => u.DisplayName).FirstOrDefault() ?? f.UploadedByUserName,
            ReceivedAt = f.ReceivedAt ?? f.CreatedAt,
            ValidatedAt = f.ValidatedAt,
            PublishedAt = f.PublishedAt,
            OffersCreated = f.OffersCreated,
            OffersUpdated = f.OffersUpdated,
            OffersSuperseded = f.OffersSuperseded,
        });

    public IQueryable<OfferFileRecordGridSource> RecordGridRows(Guid offerFileId) =>
        RecordRows(_db.OfferFileRecords.AsNoTracking().Where(r => r.OfferFileId == offerFileId));

    public IQueryable<ConsoleOfferGridSource> OfferGridRows() =>
        _db.Offers.AsNoTracking().Select(o => new ConsoleOfferGridSource
        {
            Id = o.Id,
            OfferFileId = o.OfferFileId,
            StudentId = o.StudentId,
            StudentFirstName = o.Student.FirstName,
            StudentLastName = o.Student.LastName,
            StudentPreferredName = o.Student.PreferredName,
            Sasid = o.Student.Sasid,
            SasidLast4 = o.Student.Sasid.Length > SasidSuffixLength
                ? o.Student.Sasid.Substring(o.Student.Sasid.Length - SasidSuffixLength)
                : o.Student.Sasid,
            InstitutionCode = o.Institution.Code,
            InstitutionShortName = o.Institution.ShortName,
            InstitutionSlug = o.Institution.Slug,
            InstitutionSegment = o.Institution.Segment,
            ProgramName = o.Program == null ? null : o.Program.Name,
            TermCode = o.Term.Code,
            TermName = o.Term.Name,
            OfferType = o.OfferType,
            Status = o.Status,
            EstimatedNetCost = o.Cost == null ? 0 : o.Cost.EstimatedNetCost,
            FileVersion = o.OfferFile.Version,
            IssuedAt = o.IssuedAt,
        });

    public Task<OfferFileGridSource?> GetRowAsync(Guid id, CancellationToken cancellationToken) =>
        GridRows().FirstOrDefaultAsync(f => f.Id == id, cancellationToken);

    public Task<OfferFileRecordGridSource?> GetRecordRowAsync(Guid recordId, CancellationToken cancellationToken) =>
        RecordRows(_db.OfferFileRecords.AsNoTracking().Where(r => r.Id == recordId)).FirstOrDefaultAsync(cancellationToken);

    public Task<Offer?> FindOfferAsync(Guid offerId, bool forUpdate, CancellationToken cancellationToken) =>
        (forUpdate ? _db.Offers : _db.Offers.AsNoTracking())
            .Include(o => o.Cost)
            .Include(o => o.AidItems)
            .AsSplitQuery()
            .FirstOrDefaultAsync(o => o.Id == offerId, cancellationToken);

    public Task<string?> GetActiveClaimNumberAsync(Guid offerId, CancellationToken cancellationToken) =>
        _db.Claims.AsNoTracking()
            .Where(c => c.OfferId == offerId && c.Status != ClaimStatus.Withdrawn)
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => c.ClaimNumber)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<OfferFile?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        _db.OfferFiles.FirstOrDefaultAsync(f => f.Id == id, cancellationToken);

    public async Task<IReadOnlyList<OfferFileRecord>> GetRecordsAsync(Guid offerFileId, CancellationToken cancellationToken) =>
        await _db.OfferFileRecords.Where(r => r.OfferFileId == offerFileId).OrderBy(r => r.RowNumber).ToListAsync(cancellationToken);

    public Task<OfferFileRecord?> FindRecordAsync(Guid recordId, CancellationToken cancellationToken) =>
        _db.OfferFileRecords.Include(r => r.OfferFile).FirstOrDefaultAsync(r => r.Id == recordId, cancellationToken);

    public Task<OfferFile?> FindCurrentAsync(Guid termId, CancellationToken cancellationToken) =>
        _db.OfferFiles.FirstOrDefaultAsync(f => f.TermId == termId && f.IsCurrent, cancellationToken);

    public async Task<int> NextVersionAsync(Guid termId, CancellationToken cancellationToken) =>
        // Soft-deleted versions keep their number, so the query filter is ignored here.
        (await _db.OfferFiles.IgnoreQueryFilters().Where(f => f.TermId == termId).MaxAsync(f => (int?)f.Version, cancellationToken) ?? 0) + 1;

    public Task<string?> GetTermCodeAsync(Guid termId, CancellationToken cancellationToken) =>
        _db.Terms.AsNoTracking().Where(t => t.Id == termId).Select(t => t.Code).FirstOrDefaultAsync(cancellationToken);

    public async Task<OfferFileLookups> GetLookupsAsync(string termCode, CancellationToken cancellationToken)
    {
        // About a thousand DESE students per class year in the demo; a SASID dictionary keeps every row check in memory.
        var students = await _db.Students.AsNoTracking()
            .Where(s => s.IsActive)
            .Select(s => new { s.Id, s.Sasid, s.FirstName, s.LastName, s.PreferredName })
            .ToListAsync(cancellationToken);
        var institutions = await _db.Institutions.AsNoTracking()
            .Where(i => i.IsActive && i.IsParticipating)
            .Select(i => new OfferFileInstitution(i.Id, i.Code, i.ShortName))
            .ToListAsync(cancellationToken);
        var programs = await _db.Programs.AsNoTracking()
            .Where(p => p.IsActive && p.Institution.IsActive && p.Institution.IsParticipating)
            .Select(p => new { p.InstitutionId, p.Id, p.Code, p.Name, p.DirectAdmissionEligible })
            .ToListAsync(cancellationToken);

        return new OfferFileLookups(
            termCode,
            students.ToDictionary(s => s.Sasid, s => new OfferFileStudent(s.Id, $"{s.PreferredName ?? s.FirstName} {s.LastName}"), StringComparer.Ordinal),
            institutions,
            programs.Select(p => (p.InstitutionId, new OfferFileProgram(p.Id, p.Code, p.Name, p.DirectAdmissionEligible))));
    }

    public Task<string?> GetStudentSasidAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Students.AsNoTracking().Where(s => s.Id == studentId && s.IsActive).Select(s => s.Sasid).FirstOrDefaultAsync(cancellationToken);

    public async Task<OfferFileLookups> GetOfferLookupsAsync(
        string termCode, Guid studentId, string institutionCode, CancellationToken cancellationToken)
    {
        var student = await _db.Students.AsNoTracking()
            .Where(s => s.Id == studentId && s.IsActive)
            .Select(s => new { s.Id, s.Sasid, s.FirstName, s.LastName, s.PreferredName })
            .FirstOrDefaultAsync(cancellationToken);
        var institution = await _db.Institutions.AsNoTracking()
            .Where(i => i.IsActive && i.IsParticipating && i.Code == institutionCode)
            .Select(i => new OfferFileInstitution(i.Id, i.Code, i.ShortName))
            .FirstOrDefaultAsync(cancellationToken);
        var programs = institution is null
            ? []
            : await _db.Programs.AsNoTracking()
                .Where(p => p.IsActive && p.InstitutionId == institution.Id)
                .Select(p => new { p.InstitutionId, p.Id, p.Code, p.Name, p.DirectAdmissionEligible })
                .ToListAsync(cancellationToken);

        return new OfferFileLookups(
            termCode,
            student is null
                ? new Dictionary<string, OfferFileStudent>()
                : new Dictionary<string, OfferFileStudent>
                {
                    [student.Sasid] = new(student.Id, $"{student.PreferredName ?? student.FirstName} {student.LastName}"),
                },
            institution is null ? [] : [institution],
            programs.Select(p => (p.InstitutionId, new OfferFileProgram(p.Id, p.Code, p.Name, p.DirectAdmissionEligible))));
    }

    public Task<bool> LiveOfferExistsAsync(Guid termId, Guid studentId, Guid institutionId, CancellationToken cancellationToken) =>
        _db.Offers.AsNoTracking().AnyAsync(
            o => o.TermId == termId && o.StudentId == studentId && o.InstitutionId == institutionId && o.Status != OfferStatus.Superseded,
            cancellationToken);

    public async Task<IReadOnlyList<LiveOffer>> GetLiveOffersAsync(Guid termId, CancellationToken cancellationToken) =>
        await _db.Offers.AsNoTracking()
            .Where(o => o.TermId == termId && o.Status != OfferStatus.Superseded)
            .Select(o => new LiveOffer(o.Id, o.StudentId, o.InstitutionId, o.Status))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Offer>> GetLiveOffersForUpdateAsync(Guid termId, CancellationToken cancellationToken) =>
        await _db.Offers
            .Include(o => o.Cost)
            .Include(o => o.AidItems)
            .Where(o => o.TermId == termId && o.Status != OfferStatus.Superseded)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<(string Status, DateTime At, string By)>> GetStatusChangesAsync(Guid offerFileId, CancellationToken cancellationToken)
    {
        var rows = await _db.AuditLogs.AsNoTracking()
            .Where(a => a.EntityId == offerFileId && a.EntityName == nameof(OfferFile) && a.FieldName == StatusField && a.NewValue != null)
            .OrderBy(a => a.OccurredAt)
            .Select(a => new
            {
                Status = a.NewValue!,
                a.OccurredAt,
                By = _db.AppUsers.IgnoreQueryFilters().Where(u => u.Id == a.ActorUserId).Select(u => u.DisplayName).FirstOrDefault() ?? a.ActorId,
            })
            .ToListAsync(cancellationToken);
        return rows.Select(r => (r.Status, r.OccurredAt, r.By)).ToList();
    }

    public async Task<IReadOnlyList<AuditEntryDto>> GetHistoryAsync(Guid offerFileId, int max, CancellationToken cancellationToken)
    {
        var recordIds = _db.OfferFileRecords.IgnoreQueryFilters().Where(r => r.OfferFileId == offerFileId).Select(r => r.Id);
        return await _db.AuditLogs.AsNoTracking()
            .Where(a => a.EntityId == offerFileId || (a.EntityName == nameof(OfferFileRecord) && recordIds.Contains(a.EntityId)))
            .OrderByDescending(a => a.OccurredAt)
            .ThenByDescending(a => a.Id)
            .Take(max)
            .Select(a => new AuditEntryDto(
                a.Id, a.OccurredAt, a.ActorType, a.ActorId, a.Action, a.EntityName, a.EntityId,
                a.FieldName, a.OldValue, a.NewValue, a.Reason, a.CorrelationId))
            .ToListAsync(cancellationToken);
    }

    public void Add(OfferFile file) => _db.OfferFiles.Add(file);

    public void AddRecords(IEnumerable<OfferFileRecord> records) => _db.OfferFileRecords.AddRange(records);

    public void AddOffers(IEnumerable<Offer> offers) => _db.Offers.AddRange(offers);

    public void RemoveOffer(Offer offer)
    {
        ArgumentNullException.ThrowIfNull(offer);
        _db.AidItems.RemoveRange(offer.AidItems);
        if (offer.Cost is not null)
        {
            _db.OfferCosts.Remove(offer.Cost);
        }

        _db.Offers.Remove(offer);
    }

    public void RemoveAidItems(IEnumerable<AidItem> items) => _db.AidItems.RemoveRange(items);

    private IQueryable<OfferFileRecordGridSource> RecordRows(IQueryable<OfferFileRecord> records) =>
        records.Select(r => new OfferFileRecordGridSource
        {
            Id = r.Id,
            OfferFileId = r.OfferFileId,
            RowNumber = r.RowNumber,
            Status = r.Status,
            Sasid = r.Sasid,
            StudentName = r.Student == null ? null : r.Student.LastName + ", " + (r.Student.PreferredName ?? r.Student.FirstName),
            InstitutionCode = r.InstitutionCode,
            ProgramCode = r.ProgramCode,
            OfferType = r.OfferType,
            ErrorMessages = r.ErrorMessages,
            RawData = r.RawData,
            OfferId = r.OfferId,
        });
}
