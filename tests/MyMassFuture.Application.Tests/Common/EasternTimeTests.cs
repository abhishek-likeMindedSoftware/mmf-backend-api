using MyMassFuture.Application.Common;
using MyMassFuture.Application.Tests.Fakes;

namespace MyMassFuture.Application.Tests.Common;

public class EasternTimeTests
{
    [Fact]
    public void FromUtc_in_winter_is_five_hours_behind()
    {
        var eastern = EasternTime.FromUtc(new DateTime(2027, 1, 15, 17, 0, 0, DateTimeKind.Utc));

        eastern.Should().Be(new DateTime(2027, 1, 15, 12, 0, 0));
    }

    [Fact]
    public void FromUtc_in_summer_is_four_hours_behind()
    {
        var eastern = EasternTime.FromUtc(new DateTime(2027, 7, 15, 16, 0, 0, DateTimeKind.Utc));

        eastern.Should().Be(new DateTime(2027, 7, 15, 12, 0, 0));
    }

    [Fact]
    public void FromUtc_rejects_local_times()
    {
        var act = () => EasternTime.FromUtc(new DateTime(2027, 1, 15, 12, 0, 0, DateTimeKind.Local));

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void DateOf_uses_the_eastern_date_late_in_the_evening()
    {
        // 03:30 UTC on March 15 is still 23:30 on March 14 in Boston (EDT).
        var date = EasternTime.DateOf(new DateTime(2027, 3, 15, 3, 30, 0, DateTimeKind.Utc));

        date.Should().Be(new DateOnly(2027, 3, 14));
    }

    [Fact]
    public void EndOfDayUtc_closes_at_midnight_eastern()
    {
        var end = EasternTime.EndOfDayUtc(new DateOnly(2027, 5, 1));

        end.Kind.Should().Be(DateTimeKind.Utc);
        end.Should().Be(new DateTime(2027, 5, 2, 4, 0, 0, DateTimeKind.Utc).AddTicks(-1));
    }

    [Fact]
    public void ToUtc_round_trips_with_FromUtc()
    {
        var utc = new DateTime(2027, 11, 7, 15, 45, 0, DateTimeKind.Utc);

        EasternTime.ToUtc(EasternTime.FromUtc(utc)).Should().Be(utc);
    }

    [Fact]
    public void Clock_reports_the_eastern_date()
    {
        var clock = new FakeClock(new DateTime(2027, 1, 1, 2, 0, 0, DateTimeKind.Utc));

        clock.EasternToday.Should().Be(new DateOnly(2026, 12, 31));
    }
}
