namespace MyMassFuture.Shared.Constants;

/// <summary>
/// Cross-cutting <c>errorCode</c> values. Feature codes (OFFER_*, CLAIM_* and so on) are added next to
/// their service, using the names in STUDENT_GUARDIAN_PORTAL_PLAN.md section 8.5 and DHE_CONSOLE_PLAN.md section 8.
/// </summary>
public static class ErrorCodes
{
    public const string ValidationFailed = "VALIDATION_FAILED";
    public const string NotFound = "NOT_FOUND";
    public const string Forbidden = "FORBIDDEN";
    public const string ReasonRequired = "REASON_REQUIRED";
    /// <summary>A resolution note that is missing or outside its length limits.</summary>
    public const string NoteRequired = "NOTE_REQUIRED";
    public const string PreviewReadOnly = "PREVIEW_READ_ONLY";
    /// <summary>Only the student can do this (claim, withdraw, change selection, change password); refused while staff impersonate.</summary>
    public const string ImpersonationNotAllowed = "IMPERSONATION_NOT_ALLOWED";
    /// <summary>The student's account cannot be impersonated: not linked, turned off or email not confirmed.</summary>
    public const string ImpersonationUnavailable = "IMPERSONATION_UNAVAILABLE";
    public const string OfferNotFound = "OFFER_NOT_FOUND";
    public const string OfferNotClaimable = "OFFER_NOT_CLAIMABLE";
    public const string ClaimDraftExists = "CLAIM_DRAFT_EXISTS";
    public const string ClaimNotDraft = "CLAIM_NOT_DRAFT";
    public const string ClaimNotWithdrawable = "CLAIM_NOT_WITHDRAWABLE";
    public const string ClaimChangeDeadlinePassed = "CLAIM_CHANGE_DEADLINE_PASSED";
    public const string ClaimChangeNotAllowed = "CLAIM_CHANGE_NOT_ALLOWED";
    public const string ClaimWithdrawNotAllowed = "CLAIM_WITHDRAW_NOT_ALLOWED";
    public const string ClaimAfterWithdrawalNotAllowed = "CLAIM_AFTER_WITHDRAWAL_NOT_ALLOWED";
    public const string RemindersDisabled = "REMINDERS_DISABLED";
    public const string ClaimHousingNotAvailable = "CLAIM_HOUSING_NOT_AVAILABLE";
    public const string ClaimOneProgramOnly = "CLAIM_ONE_PROGRAM_ONLY";
    public const string ClaimNotAcknowledgeable = "CLAIM_NOT_ACKNOWLEDGEABLE";
    public const string GuardianInviteExists = "GUARDIAN_INVITE_EXISTS";
    public const string GuardianNotAvailable = "GUARDIAN_NOT_AVAILABLE";
    public const string ConsentNotRequired = "CONSENT_NOT_REQUIRED";
    public const string ConsentAlreadyGiven = "CONSENT_ALREADY_GIVEN";
    public const string ConsentClosed = "CONSENT_CLOSED";
    public const string FamilyLinkInvalid = "FAMILY_LINK_INVALID";
    public const string FamilyAccessEnded = "FAMILY_ACCESS_ENDED";
    public const string NotifySmsNeedsMobile = "NOTIFY_SMS_NEEDS_MOBILE";
    public const string NotifyDeadlineInAppLocked = "NOTIFY_DEADLINE_INAPP_LOCKED";
    public const string TaskSystemCompletes = "TASK_SYSTEM_COMPLETES";
    public const string DocTypeNotAllowed = "DOC_TYPE_NOT_ALLOWED";
    public const string DocTooLarge = "DOC_TOO_LARGE";
    public const string DocSignatureMismatch = "DOC_SIGNATURE_MISMATCH";
    public const string DocLocked = "DOC_LOCKED";
    public const string ThreadClosed = "THREAD_CLOSED";
    public const string ProfileCorrectionOpen = "PROFILE_CORRECTION_OPEN";
    public const string ProfileReasonLength = "PROFILE_REASON_LENGTH";
    public const string ProfileFormNotPublished = "PROFILE_FORM_NOT_PUBLISHED";

    /// <summary>A grid export would hold more rows than the export limit (DHE_CONSOLE_PLAN.md section 8.1).</summary>
    public const string ExportTooLarge = "EXPORT_TOO_LARGE";

    /// <summary>Report builder: a row, column, value or filter field that the dataset does not offer.</summary>
    public const string ReportFieldUnknown = "REPORT_FIELD_UNKNOWN";

    /// <summary>Report builder: more groups (or pivot columns) than one result may hold.</summary>
    public const string ReportTooManyGroups = "REPORT_TOO_MANY_GROUPS";

    /// <summary>Resend confirmation: the student has no Submitted, Delivered or Acknowledged claim.</summary>
    public const string NoSubmittedClaim = "NO_SUBMITTED_CLAIM";

    /// <summary>Resend confirmation: neither the claim nor the student has an email address.</summary>
    public const string NoContactEmail = "NO_CONTACT_EMAIL";
    public const string EmailNotSent = "EMAIL_NOT_SENT";
}
