using System.Globalization;

namespace MyMassFuture.Application.Services.Reference;

/// <summary>The deadline reminder days saved in Program Settings (<c>ProgramSetting.ReminderDaysBeforeDeadline</c>, such as <c>30,14,3,0</c>).</summary>
public static class ReminderSchedule
{
    /// <summary>The days used before the settings were ever saved: the same as the <c>ProgramSetting</c> default.</summary>
    public static readonly IReadOnlyList<int> Default = [30, 14, 3, 0];

    /// <summary>The saved days, largest first and without repeats. Anything that is not a whole number of days is ignored.</summary>
    public static IReadOnlyList<int> Parse(string? saved)
    {
        if (string.IsNullOrWhiteSpace(saved))
        {
            return Default;
        }

        var days = saved.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var day) ? day : -1)
            .Where(day => day >= 0)
            .Distinct()
            .OrderByDescending(day => day)
            .ToArray();
        return days.Length == 0 ? Default : days;
    }
}
