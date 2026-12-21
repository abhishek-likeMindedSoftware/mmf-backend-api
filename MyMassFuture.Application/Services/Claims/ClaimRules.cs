using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Offers;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Claims;

/// <summary>The claimability and claim window rules (PORT-FROM-MOCK 1.1), shared by "My offers" and the claim itself so they can never disagree.</summary>
internal static class ClaimRules
{
    public const string ClaimActiveExists = "CLAIM_ACTIVE_EXISTS";
    public const string OfferNotAvailable = "OFFER_NOT_AVAILABLE";
    public const string OfferAdditionalStep = "OFFER_ADDITIONAL_STEP";
    public const string ClaimWindowClosed = "CLAIM_WINDOW_CLOSED";

    public const string ClaimAfterWithdrawal = ErrorCodes.ClaimAfterWithdrawalNotAllowed;
    public const string ClaimAfterWithdrawalText = "You withdrew your claim. Contact DHE to claim a spot at another college.";

    public static bool WindowOpen(Term term, DateTime nowUtc) => nowUtc >= term.ClaimWindowOpensAt && nowUtc <= term.ClaimDeadlineAt;

    /// <summary>
    /// Program Settings "Students can claim again after withdrawing" is off, and the student withdrew this term with no claim in
    /// progress or claimed. Changing the selection is the other way to move and has its own setting.
    /// </summary>
    public static bool ClaimAgainBlocked(bool allowClaimAfterWithdrawal, bool hasOpenClaim, bool hasWithdrawnClaim) =>
        !allowClaimAfterWithdrawal && !hasOpenClaim && hasWithdrawnClaim;

    /// <summary>
    /// Program Settings "Active claims per student": true when the student holds as many claims as allowed. A null limit is
    /// "Many", which is never reached.
    /// </summary>
    public static bool LimitReached(int activeCount, int? maxActiveClaims) => maxActiveClaims is { } max && activeCount >= max;

    /// <summary>Why a student at the limit cannot claim another spot. Needs each claim's college loaded.</summary>
    public static string LimitText(IReadOnlyCollection<Claim> activeClaims) => activeClaims.Count == 1
        ? $"You already have a claim at {activeClaims.First().Institution.ShortName}. Change your selection from Activity to claim a spot here."
        : $"You already hold {activeClaims.Count} claimed spots, the most allowed. Change your selection or withdraw a claim from Activity to claim a spot here.";

    /// <summary>
    /// First match wins. <paramref name="activeClaims"/> are the student's Submitted, Delivered and Acknowledged claims (with their
    /// colleges loaded); <paramref name="maxActiveClaims"/> is the Program Settings limit (null is no limit);
    /// <paramref name="claimAgainBlocked"/> comes from <see cref="ClaimAgainBlocked"/>.
    /// </summary>
    public static ClaimabilityDto Claimability(
        Offer offer, Term term, IReadOnlyCollection<Claim> activeClaims, int? maxActiveClaims, DateTime nowUtc, bool claimAgainBlocked = false)
    {
        // One open claim per college, whatever the limit: the offer itself, or an earlier offer from the same college.
        var here = activeClaims.FirstOrDefault(c => c.OfferId == offer.Id || c.InstitutionId == offer.InstitutionId);
        if (here is not null)
        {
            return new ClaimabilityDto(false, ClaimActiveExists, $"You claimed your spot here ({here.ClaimNumber}).");
        }

        if (offer.Status == OfferStatus.Expired) return new ClaimabilityDto(false, OfferNotAvailable, "This offer expired when the claim window closed.");
        if (offer.Status != OfferStatus.Available) return new ClaimabilityDto(false, OfferNotAvailable, $"This offer is {offer.Status.ToString().ToLowerInvariant()}.");
        if (offer.OfferType == OfferType.AdditionalStepRequired)
        {
            return new ClaimabilityDto(false, OfferAdditionalStep, offer.AdditionalStepNote ?? "The college needs an additional step before you can claim this offer.");
        }

        if (!WindowOpen(term, nowUtc)) return new ClaimabilityDto(false, ClaimWindowClosed, "The claim window is closed.");
        if (LimitReached(activeClaims.Count, maxActiveClaims))
        {
            return new ClaimabilityDto(false, ClaimActiveExists, LimitText(activeClaims));
        }

        if (claimAgainBlocked) return new ClaimabilityDto(false, ClaimAfterWithdrawal, ClaimAfterWithdrawalText);

        return new ClaimabilityDto(true, null, null);
    }
}
