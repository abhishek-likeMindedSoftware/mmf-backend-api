using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.Deliveries;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IDeliveryRepository"/>
public sealed class DeliveryRepository : IDeliveryRepository
{
    private readonly MyMassFutureDbContext _db;

    public DeliveryRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public IQueryable<DeliveryGridSource> GridRows() =>
        _db.Deliveries.AsNoTracking().Select(d => new DeliveryGridSource
        {
            Id = d.Id,
            ClaimId = d.ClaimId,
            ClaimNumber = d.Claim.ClaimNumber,
            Action = d.Action,
            ClaimWithdrawn = d.Claim.Status == ClaimStatus.Withdrawn,
            StudentId = d.Claim.StudentId,
            StudentFirstName = d.Claim.Student.FirstName,
            StudentLastName = d.Claim.Student.LastName,
            StudentPreferredName = d.Claim.Student.PreferredName,
            StudentName = d.Claim.Student.LastName + ", " + d.Claim.Student.FirstName,
            InstitutionId = d.InstitutionId,
            InstitutionCode = d.Institution.Code,
            InstitutionShortName = d.Institution.ShortName,
            InstitutionSlug = d.Institution.Slug,
            InstitutionSegment = d.Institution.Segment,
            ChannelType = d.Channel.ChannelType,
            Status = d.Status,
            AttemptCount = d.AttemptCount,
            LastAttemptAt = d.LastAttemptAt,
            LastError = d.LastError,
            ProgramName = d.Claim.Program == null ? null : d.Claim.Program.Name,
            Housing = d.Claim.HousingInterest,
            AcknowledgedAt = d.AcknowledgedAt,
            AcknowledgedBy = d.AcknowledgedByUserName == null ? null
                : _db.AppUsers.IgnoreQueryFilters().Where(u => u.UserName == d.AcknowledgedByUserName).Select(u => u.DisplayName).FirstOrDefault()
                  ?? d.AcknowledgedByUserName,
            CreatedAt = d.CreatedAt,
        });

    public async Task<DeliveryDetailView?> GetDetailAsync(Guid id, CancellationToken cancellationToken)
    {
        var delivery = await _db.Deliveries.AsNoTracking()
            .Where(d => d.Id == id)
            .Select(d => new { d.PayloadVersion, d.PayloadJson })
            .FirstOrDefaultAsync(cancellationToken);
        if (delivery is null)
        {
            return null;
        }

        var attempts = await _db.DeliveryAttempts.AsNoTracking()
            .Where(a => a.DeliveryId == id)
            .OrderBy(a => a.AttemptNumber)
            .Select(a => new DeliveryAttemptView(
                a.Id, a.AttemptNumber, a.AttemptedAt, a.Succeeded, a.HttpStatus, a.Error, a.DurationMs, a.TriggeredBy, a.ResendReason))
            .ToListAsync(cancellationToken);
        return new DeliveryDetailView(delivery.PayloadVersion, delivery.PayloadJson, attempts);
    }

    public async Task<IReadOnlyList<AuditEntryDto>> GetHistoryAsync(
        Guid id, IReadOnlyCollection<Guid> attemptIds, int max, CancellationToken cancellationToken) =>
        await _db.AuditLogs.AsNoTracking()
            .Where(a => a.EntityId == id || attemptIds.Contains(a.EntityId))
            .OrderByDescending(a => a.OccurredAt)
            .ThenByDescending(a => a.Id)
            .Take(max)
            .Select(a => new AuditEntryDto(
                a.Id, a.OccurredAt, a.ActorType, a.ActorId, a.Action, a.EntityName, a.EntityId,
                a.FieldName, a.OldValue, a.NewValue, a.Reason, a.CorrelationId))
            .ToListAsync(cancellationToken);

    public Task<Delivery?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        Loaded().FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Delivery>> FindManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await Loaded().Where(d => ids.Contains(d.Id)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> DueIdsAsync(DateTime now, int max, CancellationToken cancellationToken) =>
        await _db.Deliveries.AsNoTracking()
            .Where(d => d.Status == DeliveryStatus.Queued
                || (d.Status == DeliveryStatus.Failed && d.NextAttemptAt != null && d.NextAttemptAt <= now))
            .OrderBy(d => d.CreatedAt)
            .Select(d => d.Id)
            .Take(max)
            .ToListAsync(cancellationToken);

    public Task<InstitutionChannel?> FindActiveChannelAsync(Guid institutionId, CancellationToken cancellationToken) =>
        _db.InstitutionChannels.AsNoTracking().FirstOrDefaultAsync(c => c.InstitutionId == institutionId && c.IsActive, cancellationToken);

    public Task<DeliveryStudentView?> GetStudentAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Students.AsNoTracking()
            .Where(s => s.Id == studentId)
            .Select(s => new DeliveryStudentView(
                s.Sasid, s.FirstName, s.LastName, s.PreferredName, s.DateOfBirth, s.Email, s.MobilePhone,
                s.AddressLine1, s.AddressLine2, s.City, s.State, s.PostalCode,
                s.HighSchool.DeseOrgCode, s.HighSchool.Name, s.GraduationYear))
            .FirstOrDefaultAsync(cancellationToken);

    public void Add(Delivery delivery) => _db.Deliveries.Add(delivery);

    public void AddAttempt(DeliveryAttempt attempt) => _db.DeliveryAttempts.Add(attempt);

    /// <summary>Tracked, with what sending and acknowledging read and change: the channel, the college, the claim and its college.</summary>
    private IQueryable<Delivery> Loaded() =>
        _db.Deliveries
            .Include(d => d.Channel)
            .Include(d => d.Institution)
            .Include(d => d.Claim).ThenInclude(c => c.Institution);
}
