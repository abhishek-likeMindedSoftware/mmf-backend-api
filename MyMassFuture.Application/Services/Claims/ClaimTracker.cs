using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Claims;

/// <summary>The student's three-step tracker (PORT-FROM-MOCK 1.3). A failed delivery reads as "still sending": the student never sees a failure.</summary>
internal static class ClaimTracker
{
    public static bool IsActive(Claim claim) => claim.Status is ClaimStatus.Submitted or ClaimStatus.Delivered or ClaimStatus.Acknowledged;

    /// <summary>Null for a draft or a withdrawn claim. <paramref name="claim"/> needs its <c>Deliveries</c> loaded.</summary>
    public static TrackerDto? For(Claim claim)
    {
        if (!IsActive(claim)) return null;
        var delivery = claim.Deliveries.OrderByDescending(d => d.CreatedAt).FirstOrDefault();
        var status = delivery?.Status ?? DeliveryStatus.Queued;
        var failed = status == DeliveryStatus.Failed;
        var received = claim.Status == ClaimStatus.Acknowledged || status == DeliveryStatus.Acknowledged;
        var sent = !failed && (received || status is DeliveryStatus.Sent or DeliveryStatus.Delivered);

        return new TrackerDto(failed ? DeliveryStatus.Queued : status,
        [
            new TrackerStepDto("Submitted", "Submitted", "done", claim.SubmittedAt),
            new TrackerStepDto("SentToCollege", "Sent to college", sent ? "done" : "current", sent ? delivery?.LastAttemptAt ?? claim.SubmittedAt : null),
            new TrackerStepDto("ReceivedByCollege", "Received by college", received ? "done" : sent ? "current" : "upcoming", received ? delivery?.AcknowledgedAt : null),
        ]);
    }
}
