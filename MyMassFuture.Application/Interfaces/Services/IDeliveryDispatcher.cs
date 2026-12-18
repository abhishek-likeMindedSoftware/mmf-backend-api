using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Queues and sends deliveries (03-business-rules.md section 6). There is no background worker yet (MASTER_PLAN.md D8),
/// so a delivery is queued in the claim's own transaction and sent right after it commits; a failed one waits in the
/// console's Failed view until staff resend it.
/// </summary>
public interface IDeliveryDispatcher
{
    /// <summary>
    /// Adds a Queued delivery of <paramref name="claim"/> on its college's active channel, with the payload built now (the
    /// caller saves it with the claim change). <paramref name="claim"/> must be tracked with its college, term, program,
    /// acknowledgments and consents. Returns null when the college has no active channel: a High DeliveryFailure work
    /// item is added instead, so DHE can set one up.
    /// </summary>
    Task<Delivery?> QueueAsync(Claim claim, DeliveryAction action, CancellationToken cancellationToken);

    /// <summary>
    /// Sends one attempt of a saved delivery now and saves the outcome in one transaction: the attempt row, the delivery's
    /// status, and on the first success the claim's Delivered status with its Delivered event. After the last allowed
    /// attempt fails, a High DeliveryFailure work item. On a Portal channel nothing is sent: the attempt succeeds at once
    /// and the record waits in the college's console. <paramref name="resendReason"/> is the staff reason of a Resend
    /// (audited), null for the send that follows a submit or withdraw. Returns true when the college accepted the record.
    /// </summary>
    Task<bool> SendAsync(Guid deliveryId, string? resendReason, CancellationToken cancellationToken);
}
