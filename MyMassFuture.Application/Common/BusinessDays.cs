namespace MyMassFuture.Application.Common;

/// <summary>Working days for due dates: Monday to Friday. Public holidays are not counted yet (an open settings question).</summary>
public static class BusinessDays
{
    /// <summary>The date <paramref name="days"/> working days after <paramref name="date"/>, skipping Saturdays and Sundays.</summary>
    public static DateOnly Add(DateOnly date, int days)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(days);
        var result = date;
        while (days > 0)
        {
            result = result.AddDays(1);
            if (result.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                days--;
            }
        }

        return result;
    }
}
