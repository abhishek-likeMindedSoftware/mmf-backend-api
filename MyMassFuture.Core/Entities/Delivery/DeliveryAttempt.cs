namespace MyMassFuture.Core.Entities;

/// <summary>One send attempt of a delivery, shown on the console's Attempts tab.</summary>
public class DeliveryAttempt : BaseEntity
{
    public Guid DeliveryId { get; set; }
    public Delivery Delivery { get; set; } = null!;

    /// <summary>1, 2, 3 per delivery. Unique with the delivery.</summary>
    public int AttemptNumber { get; set; }

    public DateTime AttemptedAt { get; set; }
    public bool Succeeded { get; set; }

    /// <summary>RestApi channel only.</summary>
    public int? HttpStatus { get; set; }

    /// <summary>Shortened error text; never a secret or token.</summary>
    public string? Error { get; set; }

    public int DurationMs { get; set; }

    /// <summary><c>system</c> (the worker) or <c>staff:{userName}</c> (Resend).</summary>
    public string TriggeredBy { get; set; } = string.Empty;

    /// <summary>Required when a staff user resends.</summary>
    public string? ResendReason { get; set; }
}
