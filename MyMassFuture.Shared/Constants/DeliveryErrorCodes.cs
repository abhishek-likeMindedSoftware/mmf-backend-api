namespace MyMassFuture.Shared.Constants;

/// <summary>
/// <c>errorCode</c> values of the console Deliveries endpoints (DHE_CONSOLE_PLAN.md sections 8.3 and 8.5). Bulk acknowledge
/// never fails for one row: rows it cannot acknowledge come back in <c>skipped</c> with a plain-language reason.
/// </summary>
public static class DeliveryErrorCodes
{
    /// <summary>Resend on a delivery the college already acknowledged (only queued, failed or delivered records can be sent again).</summary>
    public const string NotResendable = "DELIVERY_NOT_RESENDABLE";
}
