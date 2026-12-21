using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Public;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Records;

// ---------- home, nav counts, welcome, lookups ----------

public sealed record NavCountsDto(int Tasks, int Documents, int Messages, int Notifications);

public enum NextStep { FinishWelcome, ReviewOffers, ResumeDraft, WaitingForConsent, Submitted, Received, Withdrawn }

public sealed record ClaimSummaryDto(
    string ClaimNumber, ClaimStatus Status, string InstitutionShortName, string OfferSlug, int CurrentStep, DateTime LastSavedAt, DateTime? SubmittedAt);

public sealed record LowestNetCostDto(decimal Amount, string InstitutionShortName, string Slug);

public sealed record TaskDto(
    Guid Id, string Title, TaskStage Stage, DateOnly? DueDate, StudentTaskStatus Status, bool IsOverdue,
    CompletionMode CompletionMode, string? InstitutionShortName, string? LinkUrl);

public sealed record ClaimEventDto(Guid Id, ClaimEventType EventType, string Summary, ActorType ActorType, DateTime OccurredAt);

/// <param name="ActiveClaims">Every claim the student holds (Submitted, Delivered or Acknowledged), oldest first.</param>
/// <param name="MaxActiveClaims">Program Settings "Active claims per student": 1, a custom number, or null for no limit.</param>
/// <param name="CanClaimMore">
/// The student holds at least one claim, has none in progress, is under the limit, and has an available offer at another college,
/// while the claim window is open: the portal offers "Claim another spot".
/// </param>
public sealed record HomeDto(
    string DisplayName, TermDto Term, int DaysLeft, int OfferCount, int CollegeCount, LowestNetCostDto? LowestNetCost,
    NextStep NextStep, ClaimSummaryDto? Claim, TrackerDto? Tracker, IReadOnlyList<TaskDto> Tasks,
    IReadOnlyList<ClaimEventDto> RecentActivity, bool ShowOnboardingReminder,
    bool ClaimWindowOpen = true, bool CanClaimAgain = true,
    IReadOnlyList<ClaimSummaryDto>? ActiveClaims = null, int? MaxActiveClaims = 1, bool CanClaimMore = false);

public sealed record WelcomeDto(ContentBlockDto Intro, int OfferCount, int CollegeCount, int DaysLeft);

public sealed record SetOnboardingStepRequest(int Step);

public sealed record LookupItemDto(string Code, string Label);

public sealed record LookupsDto(
    IReadOnlyList<LookupItemDto> Priorities, IReadOnlyList<LookupItemDto> InterestAreas, IReadOnlyList<LookupItemDto> Regions,
    IReadOnlyList<LookupItemDto> Languages, IReadOnlyList<LookupItemDto> Relationships, IReadOnlyList<LookupItemDto> WithdrawReasons,
    IReadOnlyList<LookupItemDto> CorrectionReasons);

/// <summary>
/// The activity list: a page of events, the tracker of the newest submitted claim, and every submitted claim with its tracker and
/// what the student can do with it (more than one only when Program Settings allows it).
/// </summary>
public sealed class ActivityDto : Paged<ClaimEventDto>
{
    public TrackerDto? Tracker { get; init; }

    /// <summary>Every claim the student holds (Submitted, Delivered or Acknowledged), newest first.</summary>
    public IReadOnlyList<ActivityClaimDto> Claims { get; init; } = [];
}

/// <summary>One claim the student holds, on Activity: its tracker and the withdraw and change actions open to it right now.</summary>
public sealed record ActivityClaimDto(
    string ClaimNumber, ClaimStatus Status, string InstitutionShortName, string OfferSlug, TrackerDto Tracker, ClaimChangeOptionsDto? ChangeOptions);

// ---------- profile and preferences ----------

public sealed record PendingCorrectionDto(string RequestedValue, DateTime SubmittedAt, string Status);

public sealed record ProfileFieldDto(
    string FieldName, string Label, string? Value, string? DisplayValue, string SourceLabel, bool Editable, bool RequiresReview,
    string? HelpText, PendingCorrectionDto? PendingCorrection);

public sealed record ProfileSectionViewDto(string Section, IReadOnlyList<ProfileFieldDto> Fields);

public sealed record ProfileDto(int CompletenessPercent, IReadOnlyList<string> CompletenessHints, IReadOnlyList<ProfileSectionViewDto> Sections);

/// <summary>The contact form always sends every field: an empty preferred name or mobile number clears it. A missing email, text choice or language leaves it as it is.</summary>
public sealed record UpdateContactRequest(string? PreferredName, string? Email, string? MobilePhone, bool? SmsOptIn, string? PreferredLanguage);

public sealed record AddressChangeRequest(string? Line1, string? Line2, string? City, string? State, string? PostalCode);

public sealed record CorrectionRequest(string? FieldName, string? RequestedValue, string? Reason, Guid? DocumentId);

public sealed record PreferencesDto(IReadOnlyList<string> Priorities, IReadOnlyList<string> InterestAreaCodes, IReadOnlyList<string> RegionCodes, HousingInterest? HousingInterest);

// ---------- documents ----------

public sealed record StudentDocumentDto(
    Guid Id, DocumentCategory Category, string FileName, string ContentType, long SizeBytes, DateTime UploadedAt, ActorType Source, bool CanRemove);

public sealed record DocumentRequestDto(
    Guid Id, string RequestedBy, string Title, string? Instructions, DateOnly? DueDate, DocumentRequestStatus Status, string? ReturnReason,
    IReadOnlyList<StudentDocumentDto> Uploads);

public sealed record DocumentRulesDto(int MaxMegabytes, IReadOnlyList<string> AllowedTypes);

public sealed record DocumentsDto(
    IReadOnlyList<StudentDocumentDto> FromDhe, IReadOnlyList<DocumentRequestDto> Requested, IReadOnlyList<StudentDocumentDto> Uploads, DocumentRulesDto Rules);

public sealed record DocumentFileDto(string FileName, string ContentType, Stream Content);

/// <summary>A SAS URL for one stored file; a null <c>Url</c> means read the bytes from the matching <c>/file</c> endpoint.</summary>
public sealed record FileLinkDto(string? Url, string FileName);

/// <summary>A letter the student can generate now: a published template and the claim or offer it is about.</summary>
public sealed record LetterDto(string Code, Guid SourceId, string Title, string Subject);

public sealed record GenerateLetterRequest(string Code, Guid SourceId);

// ---------- messages ----------

public sealed record ThreadSummaryDto(
    Guid Id, string Subject, string WithLabel, ThreadCategory Category, ThreadStatus Status, DateTime LastMessageAt, int UnreadCount);

public sealed record MessageDto(Guid Id, ActorType SenderType, string SenderLabel, string Body, DateTime SentAt, IReadOnlyList<StudentDocumentDto> Attachments);

public sealed record ThreadDto(
    Guid Id, string Subject, string WithLabel, ThreadCategory Category, ThreadStatus Status, DateTime LastMessageAt, int UnreadCount,
    IReadOnlyList<MessageDto> Messages);

public sealed record NewThreadRequest(string? InstitutionSlug, string? OfferSlug, string? Subject, string? Body);

public sealed record PostMessageRequest(string? Body, IReadOnlyList<Guid>? DocumentIds);

// ---------- notifications ----------

public sealed record NotificationDto(Guid Id, NotificationType Type, string Title, string Body, string? LinkUrl, DateTime CreatedAt, DateTime? ReadAt);

public sealed record NotificationPreferenceItemDto(NotificationType Type, bool InApp, bool Email, bool Sms, bool InAppLocked);

public sealed record NotificationPreferencesDto(IReadOnlyList<NotificationPreferenceItemDto> Items, IReadOnlyList<int> ReminderDays, bool SmsAvailable);
