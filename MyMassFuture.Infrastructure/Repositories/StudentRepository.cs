using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.Students;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.DTOs.Students;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IStudentRepository"/>
public sealed class StudentRepository : IStudentRepository
{
    private const int SasidSuffixLength = 4;

    private readonly MyMassFutureDbContext _db;

    public StudentRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public IQueryable<StudentGridSource> GridRows()
    {
        // Scalar subqueries (not APPLY), so SQLite translates them too. The claim subqueries name the open statuses (not "<> Withdrawn") so SQL Server can use the filtered
        // index UX_Claims_Student_Institution_Open. A student can hold more than one claim when Program Settings allows it: the grid shows the newest.
        var activity = _db.Students.AsNoTracking().Select(s => new
        {
            Student = s,
            s.HighSchool,
            ClaimNumber = _db.Claims
                .Where(c => c.StudentId == s.Id &&
                    (c.Status == ClaimStatus.Draft || c.Status == ClaimStatus.Submitted ||
                     c.Status == ClaimStatus.Delivered || c.Status == ClaimStatus.Acknowledged))
                .OrderByDescending(c => c.CreatedAt)
                .Select(c => c.ClaimNumber)
                .FirstOrDefault(),
            ClaimStatus = _db.Claims
                .Where(c => c.StudentId == s.Id &&
                    (c.Status == ClaimStatus.Draft || c.Status == ClaimStatus.Submitted ||
                     c.Status == ClaimStatus.Delivered || c.Status == ClaimStatus.Acknowledged))
                .OrderByDescending(c => c.CreatedAt)
                .Select(c => (ClaimStatus?)c.Status)
                .FirstOrDefault(),
            LastEventAt = _db.ClaimEvents
                .Where(e => e.StudentId == s.Id)
                .OrderByDescending(e => e.OccurredAt)
                .Select(e => (DateTime?)e.OccurredAt)
                .FirstOrDefault(),
        });

        return activity.Select(r => new StudentGridSource
        {
            Id = r.Student.Id,
            LastName = r.Student.LastName,
            FirstName = r.Student.FirstName,
            PreferredName = r.Student.PreferredName,
            Sasid = r.Student.Sasid,
            SasidLast4 = r.Student.Sasid.Length > SasidSuffixLength
                ? r.Student.Sasid.Substring(r.Student.Sasid.Length - SasidSuffixLength)
                : r.Student.Sasid,
            Email = r.Student.Email,
            MobilePhone = r.Student.MobilePhone,
            HighSchool = r.HighSchool.Name,
            District = r.HighSchool.District,
            ClassYear = r.Student.GraduationYear,
            LinkStatus = r.Student.LinkStatus,
            OfferCount = _db.Offers.Count(o => o.StudentId == r.Student.Id),
            ClaimNumber = r.ClaimNumber,
            ClaimStatus = r.ClaimStatus,
            LastActivityAt = r.LastEventAt == null || (r.Student.LinkedAt != null && r.Student.LinkedAt > r.LastEventAt)
                ? r.Student.LinkedAt
                : r.LastEventAt,
        });
    }

    public Task<Student360View?> Get360Async(Guid studentId, CancellationToken cancellationToken) =>
        _db.Students.AsNoTracking()
            .Where(s => s.Id == studentId)
            .Select(s => new Student360View
            {
                Id = s.Id,
                FirstName = s.FirstName,
                MiddleName = s.MiddleName,
                LastName = s.LastName,
                PreferredName = s.PreferredName,
                Sasid = s.Sasid,
                DateOfBirth = s.DateOfBirth,
                HighSchool = s.HighSchool.Name,
                District = s.HighSchool.District,
                ClassYear = s.GraduationYear,
                LinkStatus = s.LinkStatus,
                UserId = s.UserId,
                LinkedAccountEmail = s.User == null ? null : s.User.Email,
                LinkedAt = s.LinkedAt,
                CompletenessPercent = s.ProfileCompletenessPercent,
                Counts = new StudentCountsDto(
                    _db.Offers.Count(o => o.StudentId == s.Id),
                    _db.Claims.Count(c => c.StudentId == s.Id),
                    _db.StudentTasks.Count(t => t.StudentId == s.Id && t.Status != StudentTaskStatus.Done),
                    _db.StudentDocuments.Count(d => d.StudentId == s.Id),
                    _db.MessageThreads.Count(t => t.StudentId == s.Id && t.Status == ThreadStatus.Open),
                    _db.ProfileChangeRequests.Count(r => r.StudentId == s.Id &&
                        (r.Status == ChangeRequestStatus.Submitted || r.Status == ChangeRequestStatus.InReview))),
                SubmittedClaimNumber = _db.Claims
                    .Where(c => c.StudentId == s.Id &&
                        (c.Status == ClaimStatus.Submitted || c.Status == ClaimStatus.Delivered || c.Status == ClaimStatus.Acknowledged))
                    .OrderByDescending(c => c.SubmittedAt)
                    .Select(c => c.ClaimNumber)
                    .FirstOrDefault(),
                SubmittedClaimChangeDeadline = _db.Claims
                    .Where(c => c.StudentId == s.Id &&
                        (c.Status == ClaimStatus.Submitted || c.Status == ClaimStatus.Delivered || c.Status == ClaimStatus.Acknowledged))
                    .OrderByDescending(c => c.SubmittedAt)
                    .Select(c => (DateTime?)(c.Term.ChangeSelectionDeadlineAt ?? c.Term.ClaimDeadlineAt))
                    .FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);

    public Task<StudentInvitationView?> GetLatestInvitationAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.StudentInvitations.AsNoTracking()
            .Where(i => i.StudentId == studentId)
            .OrderByDescending(i => i.CreatedAt)
            .Select(i => new StudentInvitationView(i.Email, i.CreatedAt, i.ExpiresAt, i.AcceptedAt, i.RevokedAt))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<StudentCardView?> GetCardAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Students.AsNoTracking()
            .Where(s => s.Id == studentId)
            .Select(s => new StudentCardView
            {
                Id = s.Id,
                FirstName = s.FirstName,
                LastName = s.LastName,
                PreferredName = s.PreferredName,
                Sasid = s.Sasid,
                DateOfBirth = s.DateOfBirth,
                HighSchool = s.HighSchool.Name,
                ClassYear = s.GraduationYear,
                LinkStatus = s.LinkStatus,
                OfferCount = _db.Offers.Count(o => o.StudentId == s.Id),
                ClaimNumber = _db.Claims
                    .Where(c => c.StudentId == s.Id && c.Status != ClaimStatus.Withdrawn)
                    .OrderByDescending(c => c.CreatedAt)
                    .Select(c => c.ClaimNumber)
                    .FirstOrDefault(),
                ClaimStatus = _db.Claims
                    .Where(c => c.StudentId == s.Id && c.Status != ClaimStatus.Withdrawn)
                    .OrderByDescending(c => c.CreatedAt)
                    .Select(c => (ClaimStatus?)c.Status)
                    .FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);

    public Task<bool> ExistsAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Students.AnyAsync(s => s.Id == studentId, cancellationToken);

    public Task<Student?> FindAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Students.FirstOrDefaultAsync(s => s.Id == studentId, cancellationToken);

    public Task<bool> HasActiveClaimAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Claims.AsNoTracking().AnyAsync(c => c.StudentId == studentId && c.Status != ClaimStatus.Withdrawn, cancellationToken);

    public async Task<IReadOnlyList<Offer>> FindOffersForUpdateAsync(Guid studentId, CancellationToken cancellationToken) =>
        await _db.Offers
            .Include(o => o.Cost)
            .Include(o => o.AidItems)
            .Where(o => o.StudentId == studentId)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

    public void RemoveWithOffers(Student student, IEnumerable<Offer> offers)
    {
        ArgumentNullException.ThrowIfNull(student);
        ArgumentNullException.ThrowIfNull(offers);
        foreach (var offer in offers)
        {
            _db.AidItems.RemoveRange(offer.AidItems);
            if (offer.Cost is not null)
            {
                _db.OfferCosts.Remove(offer.Cost);
            }

            _db.Offers.Remove(offer);
        }

        _db.Students.Remove(student);
    }

    public async Task<IReadOnlyList<ConsoleClaimRowDto>> GetClaimsAsync(Guid studentId, CancellationToken cancellationToken)
    {
        var rows = await _db.Claims.AsNoTracking()
            .Where(c => c.StudentId == studentId)
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new
            {
                c.Id,
                c.ClaimNumber,
                c.Student.FirstName,
                c.Student.LastName,
                c.Student.PreferredName,
                c.Student.Sasid,
                Institution = new InstitutionRef(c.Institution.Code, c.Institution.ShortName, c.Institution.Slug, c.Institution.Segment),
                ProgramName = c.Program == null ? null : c.Program.Name,
                c.Status,
                c.HousingInterest,
                c.SubmittedAt,
                DeliveryStatus = c.Deliveries.OrderByDescending(d => d.CreatedAt).Select(d => (DeliveryStatus?)d.Status).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        return rows
            .Select(r => new ConsoleClaimRowDto(
                r.Id,
                r.ClaimNumber,
                new StudentRef(studentId, $"{r.PreferredName ?? r.FirstName} {r.LastName}", r.LastName, r.FirstName,
                    r.Sasid.Length > SasidSuffixLength ? r.Sasid[^SasidSuffixLength..] : r.Sasid),
                r.Institution,
                r.ProgramName,
                r.Status,
                r.HousingInterest,
                r.SubmittedAt,
                r.DeliveryStatus))
            .ToList();
    }

    public async Task<IReadOnlyList<ConsoleGuardianAccessDto>> GetGuardianAccessesAsync(Guid studentId, CancellationToken cancellationToken) =>
        await _db.GuardianAccesses.AsNoTracking()
            .Where(g => g.StudentId == studentId)
            .OrderByDescending(g => g.InvitedAt)
            .Select(g => new ConsoleGuardianAccessDto
            {
                Id = g.Id,
                GuardianName = g.Guardian == null ? null : g.Guardian.FirstName + " " + g.Guardian.LastName,
                InviteEmail = g.InviteEmail,
                Relationship = g.RelationshipCode,
                Status = g.Status,
                CanSeeOffers = g.CanSeeOffers,
                CanSeeClaimStatus = g.CanSeeClaimStatus,
                CanGetReminders = g.CanGetReminders,
                InvitedAt = g.InvitedAt,
                AcceptedAt = g.AcceptedAt,
                RevokedAt = g.RevokedAt,
                ExpiresAt = g.ExpiresAt,
                LastOpenedAt = g.LastOpenedAt,
                ConsentRequests = _db.ConsentRequests
                    .Where(r => r.GuardianAccessId == g.Id)
                    .OrderByDescending(r => r.RequestedAt)
                    .Select(r => new ConsoleConsentRequestDto(r.Claim.ClaimNumber, r.Status, r.RequestedAt, r.RespondedAt, r.TypedName))
                    .ToList(),
            })
            .ToListAsync(cancellationToken);

    public async Task<Paged<NotificationLogEntryDto>> GetNotificationLogAsync(Guid studentId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var rows = _db.NotificationLogs.AsNoTracking().Where(n => n.StudentId == studentId);
        var total = await rows.CountAsync(cancellationToken);
        var items = await rows
            .OrderByDescending(n => n.SentAt)
            .ThenByDescending(n => n.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(n => new NotificationLogEntryDto(
                n.Id, n.SentAt, n.Channel, n.To, n.RecipientName, n.Subject, n.TemplateCode, n.Provider, n.Status, n.ErrorMessage))
            .ToListAsync(cancellationToken);
        return new Paged<NotificationLogEntryDto> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
    }

    public Task<NotificationLogDetailDto?> GetNotificationLogEntryAsync(Guid studentId, Guid logId, CancellationToken cancellationToken) =>
        _db.NotificationLogs.AsNoTracking()
            .Where(n => n.Id == logId && n.StudentId == studentId)
            .Select(n => new NotificationLogDetailDto(
                n.Id, n.SentAt, n.Channel, n.To, n.RecipientName, n.Subject, n.TemplateCode, n.Provider, n.Status, n.ErrorMessage,
                n.ProviderMessageId, n.LinkUrl, n.Body))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<Paged<AuditEntryDto>> GetHistoryAsync(Guid studentId, int page, int pageSize, CancellationToken cancellationToken)
    {
        // Deleted children are included: their history stays part of the student's. Each branch names its entity so
        // SQL Server can seek the (EntityName, EntityId, OccurredAt) index.
        var offerIds = _db.Offers.IgnoreQueryFilters().Where(o => o.StudentId == studentId).Select(o => o.Id);
        var claimIds = _db.Claims.IgnoreQueryFilters().Where(c => c.StudentId == studentId).Select(c => c.Id);
        var accessIds = _db.GuardianAccesses.IgnoreQueryFilters().Where(g => g.StudentId == studentId).Select(g => g.Id);
        var preferenceIds = _db.StudentPreferences.IgnoreQueryFilters().Where(p => p.StudentId == studentId).Select(p => p.Id);
        var answerIds = _db.ProfileAnswers.IgnoreQueryFilters().Where(a => a.StudentId == studentId).Select(a => a.Id);
        var entryIds = _db.ProfileSectionEntries.IgnoreQueryFilters().Where(e => e.StudentId == studentId).Select(e => e.Id);

        var rows = _db.AuditLogs.AsNoTracking().Where(a =>
            (a.EntityName == nameof(Student) && a.EntityId == studentId) ||
            (a.EntityName == nameof(Offer) && offerIds.Contains(a.EntityId)) ||
            (a.EntityName == nameof(Claim) && claimIds.Contains(a.EntityId)) ||
            (a.EntityName == nameof(GuardianAccess) && accessIds.Contains(a.EntityId)) ||
            (a.EntityName == nameof(StudentPreference) && preferenceIds.Contains(a.EntityId)) ||
            (a.EntityName == nameof(ProfileAnswer) && answerIds.Contains(a.EntityId)) ||
            (a.EntityName == nameof(ProfileSectionEntry) && entryIds.Contains(a.EntityId)));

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
