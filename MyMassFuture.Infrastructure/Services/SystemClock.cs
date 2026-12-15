using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Services;

namespace MyMassFuture.Infrastructure.Services;

/// <summary>The real clock.</summary>
public sealed class SystemClock : IClock
{
    private readonly TimeProvider _timeProvider;

    public SystemClock(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public DateTime UtcNow => _timeProvider.GetUtcNow().UtcDateTime;

    public DateTime EasternNow => EasternTime.FromUtc(UtcNow);

    public DateOnly EasternToday => DateOnly.FromDateTime(EasternNow);
}
