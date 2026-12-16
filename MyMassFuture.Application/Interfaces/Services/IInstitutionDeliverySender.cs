using MyMassFuture.Application.Models.Deliveries;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Sends one enrollment intent record to a college over its channel (03-business-rules.md section 6). Implemented in
/// Infrastructure (HTTPS POST for RestApi); Development and Demo point at the API's FakeInstitutionEndpoint. A college
/// that refuses or cannot be reached is a failed result, never an exception; cancellation still throws.
/// </summary>
public interface IInstitutionDeliverySender
{
    Task<DeliverySendResult> SendAsync(DeliverySendRequest request, CancellationToken cancellationToken);
}
