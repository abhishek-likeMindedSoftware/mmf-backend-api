namespace MyMassFuture.Shared.Constants;

/// <summary><c>errorCode</c> values of the console Offers endpoints (DHE_CONSOLE_PLAN.md sections 8.3 and 8.5).</summary>
public static class OfferErrorCodes
{
    /// <summary>Withdraw on an offer with a claim that is not withdrawn: withdraw the claim first.</summary>
    public const string Claimed = "OFFER_CLAIMED";

    /// <summary>Withdraw on an offer that is already withdrawn, expired or superseded.</summary>
    public const string NotWithdrawable = "OFFER_NOT_WITHDRAWABLE";

    /// <summary>Add offer for a student and college that already have a live offer for the term.</summary>
    public const string Exists = "OFFER_EXISTS";

    /// <summary>Add offer for a term that has no published offer file to attach the offer to.</summary>
    public const string NoPublishedFile = "OFFER_NO_PUBLISHED_FILE";
}
