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
    /// First match wins. <paramref name="activeClaim"/> is the student's Submitted, Delivered or Acknowledged claim (with its college
    /// loaded); <paramref name="claimAgainBlocked"/> comes from <see cref="ClaimAgainBlocked"/>.
    /// </summary>
    public static ClaimabilityDto Claimability(Offer offer, Term term, Claim? activeClaim, DateTime nowUtc, bool claimAgainBlocked = false)
    {
        if (activeClaim is not null && activeClaim.OfferId == offer.Id)
        {
            return new ClaimabilityDto(false, ClaimActiveExists, $"You claimed your spot here ({activeClaim.ClaimNumber}).");
        }

        if (offer.Status == OfferStatus.Expired) return new ClaimabilityDto(false, OfferNotAvailable, "This offer expired when the claim window closed.");
        if (offer.Status != OfferStatus.Available) return new ClaimabilityDto(false, OfferNotAvailable, $"This offer is {offer.Status.ToString().ToLowerInvariant()}.");
        if (offer.OfferType == OfferType.AdditionalStepRequired)
        {
            return new ClaimabilityDto(false, OfferAdditionalStep, offer.AdditionalStepNote ?? "The college needs an additional step before you can claim this offer.");
        }

        if (!WindowOpen(term, nowUtc)) return new ClaimabilityDto(false, ClaimWindowClosed, "The claim window is closed.");
        if (activeClaim is not null)
        {
            return new ClaimabilityDto(false, ClaimActiveExists, $"You already have a claim at {activeClaim.Institution.ShortName}. Change your selection from Activity to claim a spot here.");
        }

        if (claimAgainBlocked) return new ClaimabilityDto(false, ClaimAfterWithdrawal, ClaimAfterWithdrawalText);

        return new ClaimabilityDto(true, null, null);
    }
}
