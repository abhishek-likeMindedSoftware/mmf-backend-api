using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.DataSources;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.DataSources;

/// <summary>
/// Run now on the Institution delivery source (Outbound, Api): sends what the delivery worker would send on its next pass
/// (03-business-rules.md section 6), that is every Queued delivery and every Failed one whose next attempt is due. Each send
/// is one attempt through <see cref="IDeliveryDispatcher"/>, saved on its own, with the usual backoff and work item rules.
/// </summary>
public sealed class InstitutionDeliveryRunner : IDataSourceRunner
{
    /// <summary>The most records one run sends; the rest wait for the next run.</summary>
    public const int BatchMax = 200;

    private readonly IDeliveryRepository _deliveries;
    private readonly IDeliveryDispatcher _dispatcher;
    private readonly IClock _clock;

    public InstitutionDeliveryRunner(IDeliveryRepository deliveries, IDeliveryDispatcher dispatcher, IClock clock)
    {
        _deliveries = deliveries;
        _dispatcher = dispatcher;
        _clock = clock;
    }

    public bool Handles(DataDirection direction, SourceType sourceType) =>
        direction == DataDirection.Outbound && sourceType == SourceType.Api;

    public async Task<DataSourceRunOutcome> RunAsync(Guid dataSourceId, CancellationToken cancellationToken)
    {
        var due = await _deliveries.DueIdsAsync(_clock.UtcNow, BatchMax, cancellationToken);
        if (due.Count == 0)
        {
            return new DataSourceRunOutcome(0, 0, 0, "No records were waiting to be sent.");
        }

        var sent = 0;
        foreach (var id in due)
        {
            if (await _dispatcher.SendAsync(id, resendReason: null, cancellationToken))
            {
                sent++;
            }
        }

        var message = $"Sent {sent} of {due.Count} {(due.Count == 1 ? "record" : "records")}.";
        if (due.Count == BatchMax)
        {
            message += " More may be waiting. Run again to send them.";
        }

        return new DataSourceRunOutcome(due.Count, sent, due.Count - sent, message);
    }
}
