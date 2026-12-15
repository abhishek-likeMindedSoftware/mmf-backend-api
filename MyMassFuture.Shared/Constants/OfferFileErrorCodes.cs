namespace MyMassFuture.Shared.Constants;

/// <summary><c>errorCode</c> values of the console Offer files endpoints (DHE_CONSOLE_PLAN.md sections 8.3 and 8.5).</summary>
public static class OfferFileErrorCodes
{
    public const string NotCsv = "OFFER_FILE_NOT_CSV";
    public const string TooLarge = "OFFER_FILE_TOO_LARGE";
    public const string HeaderMismatch = "OFFER_FILE_HEADER_MISMATCH";

    /// <summary>Publish before the file was validated.</summary>
    public const string NotValidated = "OFFER_FILE_NOT_VALIDATED";

    /// <summary>A change to a file that is already published or superseded.</summary>
    public const string Published = "OFFER_FILE_PUBLISHED";

    /// <summary>Fix on a row that has no errors.</summary>
    public const string RecordNotFixable = "OFFER_FILE_RECORD_NOT_FIXABLE";
}
