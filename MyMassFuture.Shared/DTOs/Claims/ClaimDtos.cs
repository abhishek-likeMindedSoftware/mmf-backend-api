using MyMassFuture.Shared.DTOs.Offers;
using MyMassFuture.Shared.DTOs.Public;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Claims;

/// <summary>One acknowledgment or consent the student sees in step 5, with the template version and whether they accepted it.</summary>
public sealed record TemplateItemDto(string Code, int Version, string Text, bool IsRequired, bool Accepted);

public sealed record ClaimContactDto(string? Email, string? MobilePhone, bool SmsOptIn, string? CommunicationLanguage);

/// <summary>NeedGuardian: nobody to ask yet. NotAsked: a guardian exists but was not asked for this claim. Requested: asked, waiting. Given. Declined: the guardian said no.</summary>
public enum GuardianConsentStatus { NotNeeded, NeedGuardian, Requested, Given, NotAsked, Declined }

/// <summary><c>GuardianAccessId</c> is the guardian the student can ask (or asked); <c>RequestedAt</c> when the request was sent.</summary>
public sealed record ClaimGuardianConsentDto(GuardianConsentStatus Status, string? GuardianName, DateTime? GivenAt, Guid? GuardianAccessId = null, DateTime? RequestedAt = null);

/// <summary>A claim as the student sees it, with everything the wizard needs to draw every step.</summary>
public sealed record ClaimDto(
    string ClaimNumber, ClaimStatus Status, int CurrentStep, DateTime LastSavedAt, DateTime? SubmittedAt,
    OfferCardDto Offer, TermDto Term, IReadOnlyList<ProgramDto> Programs,
    string? ProgramCode, bool ProgramUndecided,
    HousingInterest? HousingInterest, bool HousingAllowed, bool AccommodationFlag, bool LlcInterest,
    bool ProfileConfirmed, ClaimContactDto Contact,
    IReadOnlyList<TemplateItemDto> Acknowledgments, IReadOnlyList<TemplateItemDto> Consents, string? TypedName,
    bool RequiresGuardianConsent, ClaimGuardianConsentDto GuardianConsent,
    bool HasCollegeQuestions, string CollegeShortName,
    IReadOnlyList<string> ProgramCodes, bool AllowMultiplePrograms,
    ClaimChangeOptionsDto? ChangeOptions = null);

/// <summary>
/// What the student can do with a submitted claim now (Program Settings and the term's change-selection deadline). Null for a draft
/// or a withdrawn claim. <c>UnavailableReason</c> is <c>CLAIM_CHANGE_DEADLINE_PASSED</c> or <c>CLAIM_CHANGE_NOT_ALLOWED</c> when neither
/// action is open; <c>CanClaimAgain</c> says whether withdrawing leaves the student free to claim another offer.
/// </summary>
public sealed record ClaimChangeOptionsDto(bool CanWithdraw, bool CanChangeSelection, bool CanClaimAgain, DateTime ChangeDeadlineAt, string? UnavailableReason);

/// <summary>One step in the wizard, in the order the student sees it. <c>Key</c> is stable: profile, program, housing, contact, college, agreements.</summary>
public sealed record ClaimStepDto(int Step, string Key, string Title, bool Valid, string? Message);

public sealed record ClaimBlockerDto(string Code, string Message);

public sealed record ClaimReviewDto(ClaimDto Claim, IReadOnlyList<ClaimStepDto> Steps, IReadOnlyList<ClaimBlockerDto> Blockers);

public sealed record StartClaimRequest(string OfferSlug, bool DiscardDraft = false);

public sealed record SaveStep1Request(bool ProfileConfirmed);

/// <summary>
/// Step 2. <c>ProgramCodes</c> lists every program chosen, in order, when the college allows more than one
/// (<c>ClaimDto.AllowMultiplePrograms</c>); otherwise send one, in <c>ProgramCode</c> or as the only code in the list.
/// </summary>
public sealed record SaveStep2Request(string? ProgramCode, bool Undecided, IReadOnlyList<string>? ProgramCodes = null);

public sealed record SaveStep3Request(HousingInterest HousingInterest, bool AccommodationFlag = false, bool LlcInterest = false);

public sealed record SaveStep4Request(string? Email, string? MobilePhone, bool SmsOptIn, string? CommunicationLanguage);

public sealed record SaveStep5Request(IReadOnlyList<string>? AcceptedAcknowledgmentCodes, IReadOnlyList<string>? GrantedConsentCodes, string? TypedName);

// ---------- the college's own questions (step "Questions from {college}") ----------

/// <summary>The answers typed so far, keyed by question key. Used to evaluate the form (nothing is saved) and to save it.</summary>
public sealed class ClaimFormValuesRequest
{
    public string? Lang { get; init; }
    public IReadOnlyDictionary<string, System.Text.Json.JsonElement> Values { get; init; } = new Dictionary<string, System.Text.Json.JsonElement>();

    /// <summary>
    /// Saving the Student Profile form only: the key of one top-level section (one card the student edits). Only that section's
    /// questions are checked and written, so an empty required answer in another card does not stop it. Null saves the whole form.
    /// The college claim form ignores it.
    /// </summary>
    public string? SectionKey { get; init; }
}

/// <summary>
/// What the form shows for the answers typed so far: the server decides, the page only draws. Hidden and required lists are by question key;
/// <c>Errors</c> lists every question that would not save yet (including required ones left empty), so the page decides when to show them.
/// </summary>
public sealed record ClaimFormEvaluationDto(
    IReadOnlyList<MyMassFuture.Shared.DTOs.Profiles.PreviewCheckErrorDto> Errors,
    IReadOnlyDictionary<string, object?> Calculated,
    IReadOnlyList<string> HiddenSections,
    IReadOnlyList<string> HiddenQuestions,
    IReadOnlyList<string> RequiredQuestions);

// ---------- after the student submits ----------

/// <summary>One of the three steps the student sees: Submitted, Sent to college, Received by college. State is done, current or upcoming.</summary>
public sealed record TrackerStepDto(string Key, string Label, string State, DateTime? At);

/// <summary>The student's view of delivery. A failed delivery shows as "still sending": the student never sees a failure.</summary>
public sealed record TrackerDto(DeliveryStatus? DeliveryStatus, IReadOnlyList<TrackerStepDto> Steps);

public sealed record ConfirmationDto(ClaimDto Claim, MyMassFuture.Shared.DTOs.Public.ContentBlockDto NextSteps, TrackerDto Tracker, DateTime? EmailSentAt);

/// <summary>The confirmation email as it would be sent. Nothing is sent: the student can read it here.</summary>
public sealed record EmailPreviewDto(string Subject, string Html, DateTime SentAt);

public sealed record WithdrawRequest(string ReasonCode);

public sealed record ChangeSelectionRequest(string ReasonCode, string NewOfferSlug);

/// <summary>A downloadable file (the claim receipt).</summary>
public sealed record ClaimFileDto(string FileName, string ContentType, byte[] Content);
