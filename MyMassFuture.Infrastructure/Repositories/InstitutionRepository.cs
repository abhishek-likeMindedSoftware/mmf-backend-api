using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Institutions;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IInstitutionRepository"/>
public sealed class InstitutionRepository : IInstitutionRepository
{
    private readonly MyMassFutureDbContext _db;

    public InstitutionRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public Task<string?> FindCodeAsync(Guid institutionId, CancellationToken cancellationToken) =>
        _db.Institutions.AsNoTracking()
            .Where(i => i.Id == institutionId)
            .Select(i => i.Code)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<InstitutionCountsDto> GetCountsAsync(Guid institutionId, CancellationToken cancellationToken)
    {
        // Scalar subqueries (not APPLY), so SQLite translates them too. Claims match the Claims grid: submitted ones only.
        var counts = await _db.Institutions.AsNoTracking()
            .Where(i => i.Id == institutionId)
            .Select(i => new InstitutionCountsDto(
                _db.Programs.Count(p => p.InstitutionId == i.Id),
                _db.Programs.Count(p => p.InstitutionId == i.Id && p.IsActive && p.DirectAdmissionEligible),
                _db.Offers.Count(o => o.InstitutionId == i.Id),
                _db.Claims.Count(c => c.InstitutionId == i.Id && c.SubmittedAt != null),
                _db.AppUsers.Count(u => u.InstitutionId == i.Id && u.IsActive)))
            .FirstOrDefaultAsync(cancellationToken);
        return counts ?? new InstitutionCountsDto(0, 0, 0, 0, 0);
    }

    public Task<InstitutionTermFiguresDto?> GetTermFiguresAsync(Guid institutionId, Guid termId, CancellationToken cancellationToken) =>
        _db.Terms.AsNoTracking()
            .Where(t => t.Id == termId)
            .Select(t => new InstitutionTermFiguresDto(
                t.Code,
                t.Name,
                _db.Offers.Count(o => o.InstitutionId == institutionId && o.TermId == t.Id &&
                    o.Status != OfferStatus.Superseded && o.Status != OfferStatus.Withdrawn),
                _db.Offers.Count(o => o.InstitutionId == institutionId && o.TermId == t.Id && o.Status == OfferStatus.Claimed),
                _db.Claims.Count(c => c.InstitutionId == institutionId && c.TermId == t.Id &&
                    (c.Status == ClaimStatus.Submitted || c.Status == ClaimStatus.Delivered || c.Status == ClaimStatus.Acknowledged)),
                _db.Claims.Count(c => c.InstitutionId == institutionId && c.TermId == t.Id && c.Status == ClaimStatus.Acknowledged),
                _db.Deliveries.Count(d => d.InstitutionId == institutionId && d.Claim.TermId == t.Id && d.Status == DeliveryStatus.Failed)))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<Paged<AuditEntryDto>> GetHistoryAsync(Guid institutionId, int page, int pageSize, CancellationToken cancellationToken)
    {
        // Deleted children are included: their history stays part of the college's. Each branch names its entity so
        // SQL Server can seek the (EntityName, EntityId, OccurredAt) index.
        var programIds = _db.Programs.IgnoreQueryFilters().Where(p => p.InstitutionId == institutionId).Select(p => p.Id);
        var channelIds = _db.InstitutionChannels.IgnoreQueryFilters().Where(c => c.InstitutionId == institutionId).Select(c => c.Id);

        var rows = _db.AuditLogs.AsNoTracking().Where(a =>
            (a.EntityName == nameof(Institution) && a.EntityId == institutionId) ||
            (a.EntityName == nameof(Program) && programIds.Contains(a.EntityId)) ||
            (a.EntityName == nameof(InstitutionChannel) && channelIds.Contains(a.EntityId)));

        var total = await rows.CountAsync(cancellationToken);
        var items = await rows
            .OrderByDescending(a => a.OccurredAt)
            .ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AuditEntryDto(
                a.Id, a.OccurredAt, a.ActorType, a.ActorId, a.Action, a.EntityName, a.EntityId,
                a.FieldName, a.OldValue, a.NewValue, a.Reason, a.CorrelationId))
            .ToListAsync(cancellationToken);
        return new Paged<AuditEntryDto> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
    }
}
