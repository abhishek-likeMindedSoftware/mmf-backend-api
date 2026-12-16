using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Deliveries;

namespace MyMassFuture.Application.Tests.Fakes;

/// <summary>A college that accepts every record, or refuses every record when <see cref="Fail"/> is true. Records what was sent.</summary>
public sealed class FakeDeliverySender : IInstitutionDeliverySender
{
    public const int RefusedStatus = 503;
    public const string RefusedError = "The college answered HTTP 503.";

    public bool Fail { get; set; }

    public List<DeliverySendRequest> Sent { get; } = [];

    public Task<DeliverySendResult> SendAsync(DeliverySendRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Sent.Add(request);
        return Task.FromResult(Fail
            ? new DeliverySendResult(false, RefusedStatus, RefusedError, 5)
            : new DeliverySendResult(true, 202, null, 5));
    }
}
