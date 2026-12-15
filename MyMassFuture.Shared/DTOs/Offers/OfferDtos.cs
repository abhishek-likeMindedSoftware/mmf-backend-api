using MyMassFuture.Shared.DTOs.Public;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Offers;

/// <summary>Short college facts shown on every offer card. <c>ImageUrl</c> is null until DHE adds a photo.</summary>
public sealed record InstitutionSummaryDto(
    string Slug, string Name, string ShortName, InstitutionSegment Segment, Region Region, string City, bool HousingAvailable, string? ImageUrl);

public sealed record OfferCardDto(
    string Slug, InstitutionSummaryDto Institution, string? ProgramName, OfferType OfferType, OfferStatus Status,
    int EstimatedNetCost, bool IsSaved, bool IsSampleFigure);

public sealed record OfferListDto(TermDto Term, IReadOnlyList<OfferCardDto> Items);

public sealed record OfferCostDto(
    int Tuition, int MandatoryFees, int? Housing, int? Meals, int BooksAndSupplies, int Transportation, int Personal,
    int TotalCost, int TotalGrants, int EstimatedNetCost, bool IsSampleFigure);

public sealed record AidItemDto(AidType AidType, string Name, int Amount, bool IsGrant, bool IsEstimate);

/// <summary>Why a student can or cannot claim this offer right now. Codes: OFFER_ADDITIONAL_STEP, OFFER_NOT_AVAILABLE, CLAIM_WINDOW_CLOSED, CLAIM_ACTIVE_EXISTS.</summary>
public sealed record ClaimabilityDto(bool CanClaim, string? ReasonCode, string? ReasonText);

public sealed record OfferDetailDto(
    string Slug, InstitutionSummaryDto Institution, string? ProgramName, OfferType OfferType, OfferStatus Status,
    int EstimatedNetCost, bool IsSaved, bool IsSampleFigure,
    TermDto Term, OfferCostDto Costs, IReadOnlyList<AidItemDto> Aid, string? AdditionalStepNote,
    ClaimabilityDto Claimability, string? PrivateNote, Credential? Credential);

public sealed record CompareDto(IReadOnlyList<OfferDetailDto> Columns, IReadOnlyList<string> LowestSlugs);

public sealed record InstitutionMapItemDto(
    string Slug, string Name, string ShortName, InstitutionSegment Segment, Region Region, string City, bool HousingAvailable, string? ImageUrl,
    decimal Latitude, decimal Longitude, bool HasOffer, string? OfferSlug);

public sealed record ProgramDto(string Code, string Name, Credential Credential, string InterestArea, bool DirectAdmissionEligible);

public sealed record InstitutionProfileDto(
    string Slug, string Name, string ShortName, InstitutionSegment Segment, Region Region, string City, bool HousingAvailable, string? ImageUrl,
    decimal Latitude, decimal Longitude, bool HasOffer, string? OfferSlug,
    string? Overview, IReadOnlyList<string> Highlights, IReadOnlyList<ProgramDto> Programs,
    string? WebsiteUrl, string? AdmissionsEmail, string? AdmissionsPhone, int? UndergraduateEnrollment);

public sealed record PlanInputsDto(int ScholarshipsOutside, int FamilyContributionPerYear, int SavingsPerYear, int WorkHoursPerWeek, int HourlyWage, int OtherResources);

public sealed record PlanComputedDto(int WorkEarnings, int Covered, int GapPerYear, int GapPerMonth, int ProgramYears, int GapProgramLength);

public sealed record PlanDto(
    OfferCardDto Offer, OfferCostDto Costs, IReadOnlyList<AidItemDto> Aid, PlanInputsDto Inputs, PlanComputedDto Computed,
    ContentBlockDto Disclaimer, DateTime? LastSavedAt);

public sealed record SaveOfferRequest(bool IsSaved);

public sealed record SavedOfferResponse(bool IsSaved);

public sealed record NoteRequest(string? Note);

public sealed record NoteResponse(string? Note);

public sealed record AskQuestionRequest(string Subject, string Body);

public sealed record AskQuestionResponse(Guid ThreadId);

/// <summary>Filters for "My offers": <c>Type</c> is an offer type, <c>Segment</c> a college type, <c>Sort</c> is forYou, cost or name.</summary>
public sealed class OfferListQuery
{
    public string? Type { get; init; }
    public string? Segment { get; init; }
    public bool? Housing { get; init; }
    public string? Sort { get; init; }
}

/// <summary>Filters for the explore map and list.</summary>
public sealed class InstitutionListQuery
{
    public string? Segment { get; init; }
    public string? Region { get; init; }
    public bool? Housing { get; init; }
    public string? InterestArea { get; init; }
    public string? Q { get; init; }
}
