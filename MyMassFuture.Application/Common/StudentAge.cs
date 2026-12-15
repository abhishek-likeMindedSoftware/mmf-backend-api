namespace MyMassFuture.Application.Common;

/// <summary>Ages from birth dates, on an Eastern calendar date (consent and guardian rules use 18).</summary>
public static class StudentAge
{
    public const int AdultAge = 18;

    /// <summary>Whole years on <paramref name="today"/>.</summary>
    public static int On(DateOnly birthDate, DateOnly today)
    {
        var age = today.Year - birthDate.Year;
        return birthDate > today.AddYears(-age) ? age - 1 : age;
    }

    public static bool IsUnder18(DateOnly birthDate, DateOnly today) => On(birthDate, today) < AdultAge;
}
