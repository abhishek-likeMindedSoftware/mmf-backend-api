using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.Records;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IRecordsRepository"/>
public sealed class RecordsRepository : IRecordsRepository
{
    private const int SasidSuffixLength = 4;

    private static readonly List<ClaimStatus> ActiveStatuses = [ClaimStatus.Submitted, ClaimStatus.Delivered, ClaimStatus.Acknowledged];

    private readonly MyMassFutureDbContext _db;

    public RecordsRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    // ---------- the student ----------

    public Task<Student?> FindStudentAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Students.Include(s => s.Preference).ThenInclude(p => p!.InterestAreas).Include(s => s.HighSchool)
            .FirstOrDefaultAsync(s => s.Id == studentId, cancellationToken);

    public Task<List<Offer>> GetLiveOffersAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Offers.AsNoTracking().Include(o => o.Institution).Include(o => o.Cost)
            .Where(o => o.StudentId == studentId && o.Status != OfferStatus.Expired)
            .OrderByDescending(o => o.IssuedAt).ToListAsync(cancellationToken);

    public Task<Claim?> GetLastWithdrawnClaimAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Claims.AsNoTracking().Include(c => c.Institution).Include(c => c.Offer)
            .Where(c => c.StudentId == studentId && c.Status == ClaimStatus.Withdrawn)
            .OrderByDescending(c => c.WithdrawnAt).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Claim>> GetSubmittedClaimsAsync(Guid studentId, CancellationToken cancellationToken) =>
        await _db.Claims.AsNoTracking().Include(c => c.Institution).Include(c => c.Offer).Include(c => c.Term).Include(c => c.Deliveries)
            .Where(c => c.StudentId == studentId && ActiveStatuses.Contains(c.Status))
            .OrderByDescending(c => c.SubmittedAt).AsSplitQuery().ToListAsync(cancellationToken);

    public Task<Claim?> GetSubmittedClaimAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Claims.AsNoTracking().Include(c => c.Institution).Include(c => c.Offer).Include(c => c.Deliveries)
            .Where(c => c.StudentId == studentId && ActiveStatuses.Contains(c.Status))
            .OrderByDescending(c => c.SubmittedAt).FirstOrDefaultAsync(cancellationToken);

    // ---------- tasks ----------

    public Task<List<TaskTemplate>> GetTaskTemplatesAsync(CancellationToken cancellationToken) =>
        _db.TaskTemplates.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.SortOrder).ToListAsync(cancellationToken);

    public Task<List<StudentTask>> GetTasksAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.StudentTasks.Include(t => t.TaskTemplate).Include(t => t.Institution).Include(t => t.DocumentRequest)
            .Where(t => t.StudentId == studentId).ToListAsync(cancellationToken);

    public Task<StudentTask?> FindTaskAsync(Guid studentId, Guid taskId, CancellationToken cancellationToken) =>
        _db.StudentTasks.Include(t => t.TaskTemplate).Include(t => t.Institution)
            .FirstOrDefaultAsync(t => t.Id == taskId && t.StudentId == studentId, cancellationToken);

    public void AddTask(StudentTask task) => _db.StudentTasks.Add(task);

    public async Task<TaskEvidence> GetTaskEvidenceAsync(Guid studentId, DateTime now, CancellationToken cancellationToken) =>
        await _db.Students.AsNoTracking().Where(s => s.Id == studentId)
            .Select(s => new TaskEvidence(
                _db.OfferStudentActions.Any(a => a.StudentId == studentId && a.FirstViewedAt != null),
                _db.AffordabilityPlans.Any(p => p.StudentId == studentId),
                _db.GuardianAccesses.Any(g => g.StudentId == studentId
                    && (g.Status == GuardianAccessStatus.Active
                        || (g.Status == GuardianAccessStatus.Invited && (g.ExpiresAt == null || g.ExpiresAt > now))))))
            .FirstOrDefaultAsync(cancellationToken) ?? TaskEvidence.None;

    public void RemoveTask(StudentTask task) => _db.StudentTasks.Remove(task);

    // ---------- documents ----------

    public Task<List<StudentDocument>> GetDocumentsAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.StudentDocuments.AsNoTracking().Include(d => d.DocumentRequest)
            .Where(d => d.StudentId == studentId && !d.IsRemoved).OrderByDescending(d => d.UploadedAt).ToListAsync(cancellationToken);

    public Task<StudentDocument?> FindDocumentAsync(Guid studentId, Guid documentId, CancellationToken cancellationToken) =>
        _db.StudentDocuments.Include(d => d.DocumentRequest)
            .FirstOrDefaultAsync(d => d.Id == documentId && d.StudentId == studentId && !d.IsRemoved, cancellationToken);

    public Task<List<DocumentRequest>> GetDocumentRequestsAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.DocumentRequests.Include(r => r.Institution).Where(r => r.StudentId == studentId)
            .OrderByDescending(r => r.RequestedAt).ToListAsync(cancellationToken);

    public Task<DocumentRequest?> FindDocumentRequestAsync(Guid studentId, Guid requestId, CancellationToken cancellationToken) =>
        _db.DocumentRequests.Include(r => r.Institution).FirstOrDefaultAsync(r => r.Id == requestId && r.StudentId == studentId, cancellationToken);

    public IQueryable<DocumentRequestGridSource> DocumentRequestGridRows() =>
        _db.DocumentRequests.AsNoTracking().Select(r => new DocumentRequestGridSource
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
            InstitutionId = r.InstitutionId,
            RequestedBy = r.Institution == null ? DocumentRequestGridSource.DheLabel : r.Institution.ShortName,
            Title = r.Title,
            Instructions = r.Instructions,
            Status = r.Status,
            DueDate = r.DueDate,
            RequestedAt = r.RequestedAt,
            ReturnReason = r.ReturnReason,
            ReviewedBy = r.ReviewedByUserName,
            ReviewedAt = r.ReviewedAt,
            UploadCount = _db.StudentDocuments.Count(d => d.DocumentRequestId == r.Id && !d.IsRemoved),
            LatestFileName = _db.StudentDocuments
                .Where(d => d.DocumentRequestId == r.Id && !d.IsRemoved)
                .OrderByDescending(d => d.UploadedAt)
                .Select(d => d.FileName)
                .FirstOrDefault(),
        });

    public Task<DocumentRequestGridSource?> FindDocumentRequestRowAsync(Guid requestId, Guid? institutionScope, CancellationToken cancellationToken) =>
        DocumentRequestGridRows().FirstOrDefaultAsync(r => r.Id == requestId && (institutionScope == null || r.InstitutionId == institutionScope), cancellationToken);

    public Task<List<DocumentRequestGridSource>> GetDocumentRequestRowsAsync(Guid studentId, CancellationToken cancellationToken) =>
        DocumentRequestGridRows().Where(r => r.StudentId == studentId).OrderByDescending(r => r.RequestedAt).ToListAsync(cancellationToken);

    public Task<DocumentRequest?> FindDocumentRequestForStaffAsync(Guid requestId, Guid? institutionScope, CancellationToken cancellationToken) =>
        _db.DocumentRequests.Include(r => r.Student).Include(r => r.Institution)
            .FirstOrDefaultAsync(r => r.Id == requestId && (institutionScope == null || r.InstitutionId == institutionScope), cancellationToken);

    public Task<Student?> FindStudentBySasidAsync(string sasid, CancellationToken cancellationToken) =>
        _db.Students.FirstOrDefaultAsync(s => s.Sasid == sasid, cancellationToken);

    public Task<bool> HasOfferAtAsync(Guid studentId, Guid institutionId, CancellationToken cancellationToken) =>
        _db.Offers.AnyAsync(o => o.StudentId == studentId && o.InstitutionId == institutionId, cancellationToken);

    public async Task<List<DocumentRequestStudentView>> GetDocumentRequestStudentsAsync(
        Guid? institutionScope, string? search, int limit, CancellationToken cancellationToken)
    {
        var text = search?.Trim();
        var hasText = !string.IsNullOrEmpty(text);

        if (institutionScope is { } college)
        {
            // Students who claimed a spot at this college, each once, with the newest of their claims there.
            var claims = _db.Claims.AsNoTracking().Where(c => c.InstitutionId == college && ActiveStatuses.Contains(c.Status));
            return await _db.Students.AsNoTracking()
                .Where(s => claims.Any(c => c.StudentId == s.Id))
                .Where(s => !hasText
                    || s.FirstName.Contains(text!) || s.LastName.Contains(text!) || (s.PreferredName != null && s.PreferredName.Contains(text!))
                    || claims.Any(c => c.StudentId == s.Id && c.ClaimNumber.Contains(text!)))
                .OrderBy(s => s.LastName).ThenBy(s => s.FirstName).ThenBy(s => s.Id)
                .Take(limit)
                .Select(s => new DocumentRequestStudentView(
                    s.Id, s.FirstName, s.LastName, s.PreferredName, s.Sasid,
                    claims.Where(c => c.StudentId == s.Id).OrderByDescending(c => c.SubmittedAt).Select(c => c.ClaimNumber).FirstOrDefault(),
                    claims.Where(c => c.StudentId == s.Id).OrderByDescending(c => c.SubmittedAt).Select(c => (ClaimStatus?)c.Status).FirstOrDefault()))
                .ToListAsync(cancellationToken);
        }

        return await _db.Students.AsNoTracking()
            .Where(s => !hasText
                || s.FirstName.Contains(text!) || s.LastName.Contains(text!) || (s.PreferredName != null && s.PreferredName.Contains(text!))
                || s.Sasid.Contains(text!))
            .OrderBy(s => s.LastName).ThenBy(s => s.FirstName).ThenBy(s => s.Id)
            .Take(limit)
            .Select(s => new DocumentRequestStudentView(s.Id, s.FirstName, s.LastName, s.PreferredName, s.Sasid, null, null))
            .ToListAsync(cancellationToken);
    }

    public Task<Institution?> FindInstitutionAsync(Guid institutionId, CancellationToken cancellationToken) =>
        _db.Institutions.AsNoTracking().FirstOrDefaultAsync(i => i.Id == institutionId, cancellationToken);

    public void AddDocumentRequest(DocumentRequest request) => _db.DocumentRequests.Add(request);

    public Task<StudentDocument?> GetLatestUploadAsync(Guid requestId, CancellationToken cancellationToken) =>
        _db.StudentDocuments.AsNoTracking().Where(d => d.DocumentRequestId == requestId && !d.IsRemoved).OrderByDescending(d => d.UploadedAt).FirstOrDefaultAsync(cancellationToken);

    public Task<List<StudentDocument>> GetUploadsAsync(Guid requestId, CancellationToken cancellationToken) =>
        _db.StudentDocuments.AsNoTracking().Where(d => d.DocumentRequestId == requestId && !d.IsRemoved)
            .OrderByDescending(d => d.UploadedAt).ToListAsync(cancellationToken);

    public Task<StudentDocument?> FindDocumentForStaffAsync(Guid documentId, Guid? institutionScope, CancellationToken cancellationToken) =>
        _db.StudentDocuments.AsNoTracking().FirstOrDefaultAsync(
            d => d.Id == documentId && !d.IsRemoved
                && (institutionScope == null || (d.DocumentRequest != null && d.DocumentRequest.InstitutionId == institutionScope)),
            cancellationToken);

    public void AddDocument(StudentDocument document) => _db.StudentDocuments.Add(document);

    // ---------- threads ----------

    public Task<List<MessageThread>> GetThreadsAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.MessageThreads.AsNoTracking().Include(t => t.Institution).Include(t => t.Messages)
            .Where(t => t.StudentId == studentId).OrderByDescending(t => t.LastMessageAt).ToListAsync(cancellationToken);

    public Task<MessageThread?> FindThreadAsync(Guid studentId, Guid threadId, CancellationToken cancellationToken) =>
        _db.MessageThreads.Include(t => t.Institution).Include(t => t.Messages).ThenInclude(m => m.Attachments)
            .FirstOrDefaultAsync(t => t.Id == threadId && t.StudentId == studentId, cancellationToken);

    public Task<List<MessageThread>> GetThreadsForStaffAsync(Guid? institutionScope, Guid? studentId, CancellationToken cancellationToken) =>
        _db.MessageThreads.AsNoTracking().Include(t => t.Student).Include(t => t.Institution).Include(t => t.Messages)
            .Where(t => institutionScope == null || t.InstitutionId == institutionScope)
            .Where(t => studentId == null || t.StudentId == studentId)
            .OrderByDescending(t => t.LastMessageAt).ToListAsync(cancellationToken);

    public Task<MessageThread?> FindThreadForStaffAsync(Guid threadId, Guid? institutionScope, CancellationToken cancellationToken) =>
        _db.MessageThreads.Include(t => t.Student).Include(t => t.Institution).Include(t => t.Messages)
            .FirstOrDefaultAsync(t => t.Id == threadId && (institutionScope == null || t.InstitutionId == institutionScope), cancellationToken);

    public void AddThread(MessageThread thread) => _db.MessageThreads.Add(thread);

    public void AddMessage(Message message) => _db.Messages.Add(message);

    public Task<Institution?> FindInstitutionBySlugAsync(string slug, CancellationToken cancellationToken) =>
        _db.Institutions.AsNoTracking().FirstOrDefaultAsync(i => i.Slug == slug, cancellationToken);

    public Task<Offer?> FindOfferBySlugAsync(Guid studentId, string slug, CancellationToken cancellationToken) =>
        _db.Offers.AsNoTracking().Include(o => o.Institution)
            .Where(o => o.StudentId == studentId && o.Institution.Slug == slug).OrderByDescending(o => o.IssuedAt).FirstOrDefaultAsync(cancellationToken);

    // ---------- notifications ----------

    public async Task<(List<Notification> Items, int Total)> GetNotificationsAsync(Guid studentId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = _db.Notifications.AsNoTracking().Where(n => n.StudentId == studentId && n.Channel == NotificationChannel.InApp);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(n => n.SentAt).ThenByDescending(n => n.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task<Notification?> FindNotificationAsync(Guid studentId, Guid notificationId, CancellationToken cancellationToken) =>
        _db.Notifications.FirstOrDefaultAsync(n => n.Id == notificationId && n.StudentId == studentId && n.Channel == NotificationChannel.InApp, cancellationToken);

    public Task<List<Notification>> GetUnreadNotificationsAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Notifications.Where(n => n.StudentId == studentId && n.Channel == NotificationChannel.InApp && n.ReadAt == null).ToListAsync(cancellationToken);

    public void AddNotification(Notification notification) => _db.Notifications.Add(notification);

    public Task<List<NotificationPreference>> GetNotificationPreferencesAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.NotificationPreferences.Where(p => p.StudentId == studentId).ToListAsync(cancellationToken);

    public void AddNotificationPreference(NotificationPreference preference) => _db.NotificationPreferences.Add(preference);

    public Task<string?> GetReminderDaysAsync(CancellationToken cancellationToken) =>
        _db.ProgramSettings.AsNoTracking().OrderBy(s => s.CreatedAt).Select(s => (string?)s.ReminderDaysBeforeDeadline).FirstOrDefaultAsync(cancellationToken);

    public async Task<ProgramSetting> GetProgramSettingsAsync(CancellationToken cancellationToken) =>
        await _db.ProgramSettings.AsNoTracking().OrderBy(s => s.CreatedAt).FirstOrDefaultAsync(cancellationToken) ?? new ProgramSetting();

    // ---------- activity ----------

    public async Task<(List<ClaimEvent> Items, int Total)> GetEventsAsync(
        Guid studentId, IReadOnlyCollection<ClaimEventType>? types, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = _db.ClaimEvents.AsNoTracking().Where(e => e.StudentId == studentId);
        if (types is not null)
        {
            var list = types.ToList();
            query = query.Where(e => list.Contains(e.EventType));
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(e => e.OccurredAt).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return (items, total);
    }

    public void AddEvent(ClaimEvent claimEvent) => _db.ClaimEvents.Add(claimEvent);

    // ---------- counts ----------

    public Task<int> CountOpenTasksAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.StudentTasks.CountAsync(t => t.StudentId == studentId && t.Status != StudentTaskStatus.Done, cancellationToken);

    public Task<int> CountDocumentsToActOnAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.DocumentRequests.CountAsync(
            r => r.StudentId == studentId && (r.Status == DocumentRequestStatus.Requested || r.Status == DocumentRequestStatus.Returned), cancellationToken);

    public Task<int> CountUnreadMessagesAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Messages.CountAsync(m => m.Thread.StudentId == studentId && m.SenderType != ActorType.Student && m.ReadByStudentAt == null, cancellationToken);

    public Task<int> CountUnreadNotificationsAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Notifications.CountAsync(n => n.StudentId == studentId && n.Channel == NotificationChannel.InApp && n.ReadAt == null, cancellationToken);

    // ---------- profile ----------

    public Task<List<ProfileChangeRequest>> GetOpenCorrectionsAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.ProfileChangeRequests.Where(r => r.StudentId == studentId && (r.Status == ChangeRequestStatus.Submitted || r.Status == ChangeRequestStatus.InReview))
            .ToListAsync(cancellationToken);

    public void AddCorrection(ProfileChangeRequest request) => _db.ProfileChangeRequests.Add(request);

    public Task<List<LookupValue>> GetLookupValuesAsync(string category, CancellationToken cancellationToken) =>
        _db.LookupValues.AsNoTracking().Where(l => l.LookupCategory.Code == category && l.IsActive).OrderBy(l => l.SortOrder).ToListAsync(cancellationToken);

    public Task<List<InterestArea>> GetInterestAreasAsync(CancellationToken cancellationToken) =>
        _db.InterestAreas.OrderBy(a => a.SortOrder).ToListAsync(cancellationToken);

    public Task<ProfileSubmission?> FindProfileSubmissionAsync(Guid studentId, Guid templateId, CancellationToken cancellationToken) =>
        _db.ProfileSubmissions.FirstOrDefaultAsync(s => s.StudentId == studentId && s.ClaimId == null && s.TemplateId == templateId, cancellationToken);

    public void AddProfileSubmission(ProfileSubmission submission) => _db.ProfileSubmissions.Add(submission);

    public void AddProfileAnswer(ProfileAnswer answer) => _db.ProfileAnswers.Add(answer);

    public void RemoveProfileAnswer(ProfileAnswer answer) => _db.ProfileAnswers.Remove(answer);
}
