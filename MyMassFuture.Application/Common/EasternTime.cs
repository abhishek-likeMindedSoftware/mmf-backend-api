namespace MyMassFuture.Application.Common;

/// <summary>Conversions between UTC and Eastern Time (America/New_York, with daylight saving).</summary>
public static class EasternTime
{
    /// <summary>IANA id; .NET resolves it on Windows too (ICU), so no Windows-only id is needed.</summary>
    public const string TimeZoneId = "America/New_York";

    public static TimeZoneInfo Zone { get; } = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);

    /// <summary>A UTC instant as Eastern wall-clock time.</summary>
    public static DateTime FromUtc(DateTime utc)
    {
        if (utc.Kind == DateTimeKind.Local)
        {
            throw new ArgumentException("Pass a UTC DateTime, not a local one.", nameof(utc));
        }

        return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);
    }

    /// <summary>Eastern wall-clock time as a UTC instant.</summary>
    public static DateTime ToUtc(DateTime eastern)
    {
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(eastern, DateTimeKind.Unspecified), Zone);
    }

    /// <summary>The Eastern date of a UTC instant.</summary>
    public static DateOnly DateOf(DateTime utc) => DateOnly.FromDateTime(FromUtc(utc));

    /// <summary>The UTC instant of the start (00:00 Eastern) of an Eastern date.</summary>
    public static DateTime StartOfDayUtc(DateOnly easternDate) => ToUtc(easternDate.ToDateTime(TimeOnly.MinValue));

    /// <summary>The UTC instant of the end (23:59:59.9999999 Eastern) of an Eastern date, for deadlines that close at the end of the day.</summary>
    public static DateTime EndOfDayUtc(DateOnly easternDate) => StartOfDayUtc(easternDate.AddDays(1)).AddTicks(-1);
}
