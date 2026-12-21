using MyMassFuture.Application.Models.Records;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>
/// The student's own records: checklist tasks, documents and their requests, message threads, notifications, the activity
/// list, profile corrections and the option lists. Every method that takes a student id only ever returns that student's rows.
/// </summary>
public interface IRecordsRepository
{
    // ---------- the student ----------

    /// <summary>The student with preferences and interest areas, tracked (the profile and onboarding services change it).</summary>
    Task<Student?> FindStudentAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>Offers that are not expired, with college and cost, newest first.</summary>
    Task<List<Offer>> GetLiveOffersAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>The last claim the student withdrew, or null.</summary>
    Task<Claim?> GetLastWithdrawnClaimAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>The newest claim that was submitted and not withdrawn (Submitted, Delivered or Acknowledged), or null.</summary>
    Task<Claim?> GetSubmittedClaimAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>
    /// Every claim that was submitted and not withdrawn, newest first, with college, offer, term and deliveries. More than one only
    /// when Program Settings lets a student hold more than one claim.
    /// </summary>
    Task<IReadOnlyList<Claim>> GetSubmittedClaimsAsync(Guid studentId, CancellationToken cancellationToken);

    // ---------- tasks ----------

    Task<List<TaskTemplate>> GetTaskTemplatesAsync(CancellationToken cancellationToken);
    Task<List<StudentTask>> GetTasksAsync(Guid studentId, CancellationToken cancellationToken);
    Task<StudentTask?> FindTaskAsync(Guid studentId, Guid taskId, CancellationToken cancellationToken);
    void AddTask(StudentTask task);
    void RemoveTask(StudentTask task);

    /// <summary>
    /// What the student has already done that a checklist step asks for, in one query. A guardian invite counts while it is
    /// active or still open at <paramref name="now"/>.
    /// </summary>
    Task<TaskEvidence> GetTaskEvidenceAsync(Guid studentId, DateTime now, CancellationToken cancellationToken);

    // ---------- documents ----------

    Task<List<StudentDocument>> GetDocumentsAsync(Guid studentId, CancellationToken cancellationToken);
    Task<StudentDocument?> FindDocumentAsync(Guid studentId, Guid documentId, CancellationToken cancellationToken);
    Task<List<DocumentRequest>> GetDocumentRequestsAsync(Guid studentId, CancellationToken cancellationToken);
    Task<DocumentRequest?> FindDocumentRequestAsync(Guid studentId, Guid requestId, CancellationToken cancellationToken);
    void AddDocument(StudentDocument document);

    /// <summary>
    /// The Document requests grid source (no tracking): every request with its student, the college that asked (or DHE) and its
    /// uploads. The caller narrows it to one college or one student.
    /// </summary>
    IQueryable<DocumentRequestGridSource> DocumentRequestGridRows();

    /// <summary>One request's grid row, or null when it is unknown or (with <paramref name="institutionScope"/>) another college's.</summary>
    Task<DocumentRequestGridSource?> FindDocumentRequestRowAsync(Guid requestId, Guid? institutionScope, CancellationToken cancellationToken);

    /// <summary>One student's requests as grid rows, newest first.</summary>
    Task<List<DocumentRequestGridSource>> GetDocumentRequestRowsAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>The request, tracked, with its student and college; null when unknown or (with <paramref name="institutionScope"/>) another college's.</summary>
    Task<DocumentRequest?> FindDocumentRequestForStaffAsync(Guid requestId, Guid? institutionScope, CancellationToken cancellationToken);
    Task<Student?> FindStudentBySasidAsync(string sasid, CancellationToken cancellationToken);
    Task<bool> HasOfferAtAsync(Guid studentId, Guid institutionId, CancellationToken cancellationToken);

    /// <summary>
    /// Students a document may be requested from, by last name, at most <paramref name="limit"/>. With <paramref name="institutionScope"/>: only
    /// students who claimed a spot there (submitted, delivered or acknowledged), each once, with their newest claim. Without it: every student.
    /// <paramref name="search"/> matches the name, the SASID (staff) or the claim number (college).
    /// </summary>
    Task<List<DocumentRequestStudentView>> GetDocumentRequestStudentsAsync(Guid? institutionScope, string? search, int limit, CancellationToken cancellationToken);
    Task<Institution?> FindInstitutionAsync(Guid institutionId, CancellationToken cancellationToken);
    void AddDocumentRequest(DocumentRequest request);

    /// <summary>The newest file the student uploaded for a request, or null.</summary>
    Task<StudentDocument?> GetLatestUploadAsync(Guid requestId, CancellationToken cancellationToken);

    /// <summary>Every upload for a request that the student has not removed, newest first.</summary>
    Task<List<StudentDocument>> GetUploadsAsync(Guid requestId, CancellationToken cancellationToken);

    /// <summary>
    /// A student document staff may open: any document for DHE staff; for a college (<paramref name="institutionScope"/>) only a
    /// file uploaded for one of its own requests. Null when unknown, removed or out of scope.
    /// </summary>
    Task<StudentDocument?> FindDocumentForStaffAsync(Guid documentId, Guid? institutionScope, CancellationToken cancellationToken);

    // ---------- threads ----------

    Task<List<MessageThread>> GetThreadsAsync(Guid studentId, CancellationToken cancellationToken);
    Task<MessageThread?> FindThreadAsync(Guid studentId, Guid threadId, CancellationToken cancellationToken);
    void AddThread(MessageThread thread);

    /// <summary>
    /// Every conversation staff may see (all of them, or one college's; one student's when <paramref name="studentId"/> is given),
    /// newest first, with the student and messages.
    /// </summary>
    Task<List<MessageThread>> GetThreadsForStaffAsync(Guid? institutionScope, Guid? studentId, CancellationToken cancellationToken);
    Task<MessageThread?> FindThreadForStaffAsync(Guid threadId, Guid? institutionScope, CancellationToken cancellationToken);
    void AddMessage(Message message);
    Task<Institution?> FindInstitutionBySlugAsync(string slug, CancellationToken cancellationToken);
    Task<Offer?> FindOfferBySlugAsync(Guid studentId, string slug, CancellationToken cancellationToken);

    // ---------- notifications ----------

    Task<(List<Notification> Items, int Total)> GetNotificationsAsync(Guid studentId, int page, int pageSize, CancellationToken cancellationToken);
    Task<Notification?> FindNotificationAsync(Guid studentId, Guid notificationId, CancellationToken cancellationToken);
    Task<List<Notification>> GetUnreadNotificationsAsync(Guid studentId, CancellationToken cancellationToken);
    void AddNotification(Notification notification);
    Task<List<NotificationPreference>> GetNotificationPreferencesAsync(Guid studentId, CancellationToken cancellationToken);
    void AddNotificationPreference(NotificationPreference preference);

    /// <summary>The reminder days from Program Settings, as the comma-separated list saved there (<c>30,14,3,0</c>); empty before the first save.</summary>
    Task<string?> GetReminderDaysAsync(CancellationToken cancellationToken);

    /// <summary>The Program Settings row, read-only; the defaults before the first save.</summary>
    Task<ProgramSetting> GetProgramSettingsAsync(CancellationToken cancellationToken);

    // ---------- activity ----------

    /// <summary>A page of the student's events, newest first; <paramref name="types"/> null means every type.</summary>
    Task<(List<ClaimEvent> Items, int Total)> GetEventsAsync(Guid studentId, IReadOnlyCollection<ClaimEventType>? types, int page, int pageSize, CancellationToken cancellationToken);
    void AddEvent(ClaimEvent claimEvent);

    // ---------- counts for the menu badges ----------

    Task<int> CountOpenTasksAsync(Guid studentId, CancellationToken cancellationToken);
    Task<int> CountDocumentsToActOnAsync(Guid studentId, CancellationToken cancellationToken);
    Task<int> CountUnreadMessagesAsync(Guid studentId, CancellationToken cancellationToken);
    Task<int> CountUnreadNotificationsAsync(Guid studentId, CancellationToken cancellationToken);

    // ---------- profile ----------

    Task<List<ProfileChangeRequest>> GetOpenCorrectionsAsync(Guid studentId, CancellationToken cancellationToken);
    void AddCorrection(ProfileChangeRequest request);
    Task<List<LookupValue>> GetLookupValuesAsync(string category, CancellationToken cancellationToken);
    Task<List<InterestArea>> GetInterestAreasAsync(CancellationToken cancellationToken);

    /// <summary>The student's profile submission for a template version (not a claim's), or null.</summary>
    Task<ProfileSubmission?> FindProfileSubmissionAsync(Guid studentId, Guid templateId, CancellationToken cancellationToken);
    void AddProfileSubmission(ProfileSubmission submission);
    void AddProfileAnswer(ProfileAnswer answer);
    void RemoveProfileAnswer(ProfileAnswer answer);
}

/// <summary>Steps the student has taken that tick off checklist tasks: an offer opened, a cost plan saved, a guardian invited.</summary>
public sealed record TaskEvidence(bool ViewedAnOffer, bool SavedACostPlan, bool InvitedAGuardian)
{
    public static readonly TaskEvidence None = new(false, false, false);
}

/// <summary>A student in the document request picker; the claim is set when the list is for a college.</summary>
public sealed record DocumentRequestStudentView(
    Guid Id, string FirstName, string LastName, string? PreferredName, string Sasid, string? ClaimNumber, ClaimStatus? ClaimStatus);
