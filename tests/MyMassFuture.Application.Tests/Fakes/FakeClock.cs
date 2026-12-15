using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Services;

namespace MyMassFuture.Application.Tests.Fakes;

/// <summary>A clock the test sets.</summary>
public sealed class FakeClock : IClock
{
    public FakeClock(DateTime utcNow)
    {
        UtcNow = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }

    public DateTime UtcNow { get; set; }

    public DateTime EasternNow => EasternTime.FromUtc(UtcNow);

    public DateOnly EasternToday => DateOnly.FromDateTime(EasternNow);

    public void Advance(TimeSpan by) => UtcNow = UtcNow.Add(by);
}
