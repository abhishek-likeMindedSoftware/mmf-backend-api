using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.DTOs.Offers;
using MyMassFuture.Shared.DTOs.Public;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Family;

// ---------- the student's side (/api/portal/guardians) ----------

/// <summary>One invitation. <c>Link</c> is only set on the response that created or renewed it (the server keeps a hash, never the token): the demo's "Copy link" button. Nothing is emailed.</summary>
public sealed record GuardianAccessDto(
    Guid Id, string InviteEmail, string? GuardianName, string RelationshipCode, GuardianAccessStatus Status,
    bool CanSeeOffers, bool CanSeeClaimStatus, bool CanGetReminders,
    DateTime? InvitedAt, DateTime? ExpiresAt, DateTime? LastOpenedAt, string? Link);

public sealed record InviteGuardianRequest(
    string FirstName, string LastName, string InviteEmail, string RelationshipCode, bool CanSeeOffers, bool CanSeeClaimStatus, bool CanGetReminders);

public sealed record UpdateGuardianPermissionsRequest(bool CanSeeOffers, bool CanSeeClaimStatus, bool CanGetReminders);

/// <summary>The student asks one guardian to consent to this claim.</summary>
public sealed record AskConsentRequest(Guid GuardianAccessId);

/// <summary>A consent request as the student sees it. <c>Link</c> is set only when the request is created or renewed.</summary>
public sealed record ConsentRequestDto(
    Guid Id, string ClaimNumber, Guid GuardianAccessId, string GuardianName, ConsentRequestStatus Status,
    DateTime RequestedAt, DateTime ExpiresAt, DateTime? RespondedAt, string? Link);

// ---------- the guardian's side (/api/family, no sign-in: a secure link and a short session) ----------

public sealed record OpenFamilyLinkRequest(string Token);

/// <summary>What opening the link tells the page: who is looking at whose plan, and where to go next.</summary>
public sealed record FamilySessionDto(
    Guid StudentId, string StudentFirstName, string GuardianName, string RelationshipCode, string? ConsentClaimNumber);

public sealed record FamilyStudentDto(Guid StudentId, string DisplayName, bool CanSeeOffers, bool CanSeeClaimStatus, bool CanGetReminders);

public sealed record FamilyConsentRequestDto(string ClaimNumber, string InstitutionShortName, string Status);

public sealed record FamilyClaimSummaryDto(
    string ClaimNumber, ClaimStatus Status, string InstitutionShortName, string OfferSlug, int CurrentStep, DateTime LastSavedAt, DateTime? SubmittedAt);

/// <summary>The plan a guardian may see. Offers and claim are null when the student did not share them.</summary>
public sealed record FamilyPlanDto(
    FamilyStudentDto Student, TermDto Term, int DaysLeft,
    IReadOnlyList<OfferCardDto>? Offers, FamilyClaimSummaryDto? Claim, TrackerDto? Tracker,
    IReadOnlyList<FamilyConsentRequestDto> ConsentRequests);

public sealed record FamilyConsentTextDto(string Code, int Version, string Text);

public sealed record FamilyConsentDto(
    string ClaimNumber, string StudentName, string InstitutionName, string? ProgramName, string TermName,
    FamilyConsentTextDto Consent, string Status, DateTime? GivenAt);

public sealed record GiveConsentRequest(string Code, int Version, bool Agree, string TypedName);

public sealed record DeclineConsentRequest(string? Reason);
