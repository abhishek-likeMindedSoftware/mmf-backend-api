using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Deliveries;

/// <summary>
/// What happens when a college confirms it has a claim (03-business-rules.md section 6): the claim and its delivery become
/// Acknowledged, the student's Activity gets the event and an in-app notification, and the tracker reads "Received by
/// college". One place for the Deliveries and the Claims pages. Adds the rows; the caller saves them in one transaction.
/// </summary>
internal static class CollegeAcknowledgement
{
    public static void Apply(Claim claim, Delivery? delivery, IClaimRepository claims, string acknowledgedBy, DateTime now)
    {
        var college = claim.Institution.ShortName;
        claim.Status = ClaimStatus.Acknowledged;
        claim.LastSavedAt = now;
        if (delivery is not null)
        {
            MarkDelivery(delivery, acknowledgedBy, now);
        }

        var received = new ClaimEvent
        {
            StudentId = claim.StudentId, ClaimId = claim.Id, OfferId = claim.OfferId, EventType = ClaimEventType.Acknowledged,
            Summary = $"{college} confirmed it has your claim.", ActorType = ActorType.Institution, OccurredAt = now,
        };
        claims.AddEvent(received);
        claim.Events.Add(received);
        claims.AddNotification(new Notification
        {
            StudentId = claim.StudentId, Type = NotificationType.Claim, Channel = NotificationChannel.InApp,
            Title = $"{college} has your claim", Body = $"{college} confirmed it received claim {claim.ClaimNumber}.",
            LinkUrl = $"/portal/claim/{claim.ClaimNumber}/confirmation", Status = NotificationStatus.Sent, SentAt = now,
        });
    }

    /// <summary>The delivery side alone (a withdrawal record leaves the withdrawn claim as it is).</summary>
    public static void MarkDelivery(Delivery delivery, string acknowledgedBy, DateTime now)
    {
        delivery.Status = DeliveryStatus.Acknowledged;
        delivery.AcknowledgedAt = now;
        delivery.AcknowledgedByUserName = acknowledgedBy;
    }
}
