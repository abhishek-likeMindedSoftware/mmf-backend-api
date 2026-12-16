namespace MyMassFuture.Shared.Constants;

/// <summary><c>errorCode</c> values of the console Profile corrections endpoints (DHE_CONSOLE_PLAN.md sections 8.3 and 8.5).</summary>
public static class CorrectionErrorCodes
{
    /// <summary>Approve or reject on a request that is already approved or rejected.</summary>
    public const string AlreadyResolved = "CORRECTION_ALREADY_RESOLVED";

    /// <summary>The requested value cannot be written to the record as it is (not a date, an unknown high school, an address that does not read).</summary>
    public const string ValueInvalid = "CORRECTION_VALUE_INVALID";
}
