namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// The only source of "now" in services, so rules with deadlines can be tested. Data is stored in UTC;
/// business dates (claim deadlines, due dates, nightly jobs) are Eastern Time dates.
/// </summary>
public interface IClock
{
    /// <summary>Now, <see cref="DateTimeKind.Utc"/>.</summary>
    DateTime UtcNow { get; }

    /// <summary>Now in Eastern Time (<see cref="DateTimeKind.Unspecified"/>).</summary>
    DateTime EasternNow { get; }

    /// <summary>Today's date in Eastern Time.</summary>
    DateOnly EasternToday { get; }
}
