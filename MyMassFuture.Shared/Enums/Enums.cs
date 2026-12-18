namespace MyMassFuture.Shared.Enums;

// Every enum in the model, in one file (Documents/docs/mymassfuture/02-data-model.md, "Enum list").
// They live in Shared, not Core, because request and response DTOs (Shared) use them on the wire and Shared
// cannot reference Core. Stored as their names (nvarchar(40)) and sent as strings, so member order never matters
// to the database or the API; the first member is only the CLR default.

// ---------- 1. Reference and program setup ----------

public enum InstitutionSegment { CommunityCollege, StateUniversity, UMass }

public enum Region { Western, Central, Northeast, MetroBoston, Southeast }

public enum Credential { Certificate, Associate, Bachelor }

// ---------- 2. Student profile and 3. identity and linking ----------

public enum LinkStatus { NotLinked, LinkedByVerification, LinkedByDhe, Locked }

public enum LinkStep { FindRecord, VerifyIdentity }

/// <summary>
/// <c>Issued</c>: an identity question set was shown and not answered yet (answering it sets Passed, Failed or Locked on the
/// same row). <c>Unlocked</c>: DHE staff unlocked the record,
/// which starts the failed-set count again at zero.
/// </summary>
public enum LinkResult { NoMatch, MultipleMatches, Matched, Passed, Failed, Locked, Issued, Unlocked }

public enum HousingInterest { OnCampus, Commute, Undecided }

public enum GuardianAccessStatus { Invited, Active, Revoked, Expired }

/// <summary>A guardian consent request for one claim.</summary>
public enum ConsentRequestStatus { Requested, Granted, Declined, Expired, Cancelled }

public enum ChangeRequestStatus { Submitted, InReview, Approved, Rejected }

// ---------- 4. Offers and 5. claims ----------

public enum OfferType { DirectAdmission, AdditionalStepRequired }

public enum OfferStatus { Available, Claimed, Withdrawn, Expired, Superseded }

public enum AidType { FederalPell, MassGrantPlus, StateGrant, Institutional, Scholarship, Other }

public enum ClaimStatus { Draft, Submitted, Delivered, Acknowledged, Withdrawn }

public enum ConsentParty { Student, Guardian }

public enum ClaimEventType
{
    OfferViewed,
    OfferSaved,
    ClaimStarted,
    StepSaved,
    ClaimSubmitted,
    DeliveryQueued,
    Delivered,
    Acknowledged,
    ClaimWithdrawn,
    SelectionChanged,
    ProfileUpdated,
    DocumentUploaded,
    GuardianConsented,
    GuardianDeclined,
}

/// <summary>Who performed an action.</summary>
public enum ActorType { Student, Guardian, Staff, Institution, System }

// ---------- 6. Delivery to institutions ----------

/// <summary>
/// How a college receives its records. <see cref="Portal"/> is the college's own view of the DHE Console: nothing is sent
/// anywhere, so a record is Delivered as soon as it is saved and waits there for the college to acknowledge it.
/// </summary>
public enum ChannelType { RestApi, Sftp, Crm, Portal }

public enum DeliveryStatus { Queued, Sent, Delivered, Failed, Acknowledged }

/// <summary>What a delivery tells the college: a claim, or that the student withdrew it (payload <c>"action"</c>).</summary>
public enum DeliveryAction { Claim, Withdraw }

// ---------- 7. Tasks and documents ----------

public enum TaskStage { ReviewOffers, Claim, AfterClaim, GetReady }

public enum TaskCondition { Always, HasOffers, NoActiveClaim, ClaimSubmitted, HousingOnCampus, Under18, OpenDocumentRequest }

public enum DueRule { None, DaysBeforeClaimDeadline, DaysBeforeTermStart, DaysAfterClaimSubmitted }

public enum CompletionMode { System, Student }

/// <summary>
/// A checklist task's status. Named <c>StudentTaskStatus</c>, not <c>TaskStatus</c>, so it never collides with
/// <see cref="System.Threading.Tasks.TaskStatus"/> under implicit usings.
/// </summary>
public enum StudentTaskStatus { NotStarted, Done }

public enum DocumentRequestStatus { Requested, Uploaded, Accepted, Returned }

public enum DocumentCategory { OfferLetter, ClaimReceipt, Requested, Other }

// ---------- 8. Messages and notifications ----------

public enum NotificationType { Deadline, Offer, Claim, Document, Message, Profile, System }

public enum NotificationChannel { InApp, Email, Sms }

public enum NotificationStatus { Queued, Sent, Failed, Read }

public enum NotificationLogStatus { Sent, Failed }

public enum ThreadCategory { Question, General, DocumentRequest }

public enum ThreadStatus { Open, Closed }

// ---------- 9. Content and rules ----------

public enum PublishStatus { Draft, Published, Retired }

// ---------- 10. Data intake and operations ----------

public enum DataDirection { Inbound, Outbound }

public enum SourceType { FileUpload, Sftp, Api, IdentityProvider }

public enum RunStatus { Succeeded, Failed, Partial }

public enum FieldTransform { None, Trim, Upper, ParseDate, LookupCode, Digits }

public enum OfferFileStatus { Received, Validating, Validated, Published, Superseded, Failed }

public enum RecordStatus { Valid, Error, Duplicate, Fixed, Loaded }

public enum WorkItemType { UnmatchedStudent, LockedAccount, OfferFileError, DeliveryFailure, ProfileCorrection, StudentQuestion }

public enum Priority { Low, Normal, High }

public enum WorkItemStatus { New, InProgress, Resolved }

// ---------- 11. Accounts and access ----------

/// <summary>
/// What an <c>AuthToken</c> is for. ImpersonationHandoff: the single-use code that moves a staff "Impersonate" from
/// the console to the portal (MASTER_PLAN.md section 5.2).
/// </summary>
public enum AuthTokenPurpose { EmailVerification, PasswordReset, ImpersonationHandoff }

// ---------- 12. Profile templates ----------

/// <summary>What a profile question stores and shows: docs/mymassfuture/profile-question-types.md. Stored as a string.</summary>
public enum ProfileFieldType
{
    ShortText,
    LongText,
    Email,
    Phone,
    Number,
    Decimal,
    Currency,
    Date,
    Year,
    YesNo,
    Toggle,
    SingleChoice,
    MultiChoice,
    Ranking,
    Acknowledgement,
    Signature,
    File,
    Address,
    Matrix,
    Content,
    Display,
    Reference,
    Calculation,
    Hidden,
}

public enum ProfileTemplatePurpose { Profile, ClaimQuestions }

public enum ProfileAudience { Student, Guardian }

public enum ProfileSubmissionStatus { InProgress, Completed }

/// <summary>Who a console role is for: DHE staff (every college) or college users (one college).</summary>
public enum RoleAudience { Staff, Institution }

// ---------- Console overview ----------

/// <summary>A stage of the Overview's linking funnel (DHE_CONSOLE_PLAN.md section 8.2, <c>OverviewDto.funnel</c>).</summary>
public enum OverviewFunnelStage { Offers, Linked, ClaimStarted, Submitted }
