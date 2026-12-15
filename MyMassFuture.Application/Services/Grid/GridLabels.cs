using System.Globalization;
using System.Text;

namespace MyMassFuture.Application.Services.Grid;

/// <summary>Grid values as text: the <c>value</c> sent back in filters and the <c>label</c> shown to people.</summary>
public static class GridLabels
{
    public const string DateFormat = "yyyy-MM-dd";
    public const string Blank = "(Blank)";
    public const string Yes = "Yes";
    public const string No = "No";

    /// <summary>The filter value for a key: enum names, <c>true</c>/<c>false</c>, dates as yyyy-MM-dd, invariant numbers.</summary>
    public static string ValueOf(object? value) => value switch
    {
        null => string.Empty,
        string text => text,
        bool flag => flag ? "true" : "false",
        DateTime dateTime => dateTime.ToString(DateFormat, CultureInfo.InvariantCulture),
        DateOnly date => date.ToString(DateFormat, CultureInfo.InvariantCulture),
        Enum item => item.ToString(),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    /// <summary>The display text: an enum value in sentence case ("Linked by verification"), Yes or No for flags.</summary>
    public static string LabelOf(object? value) => value switch
    {
        null => Blank,
        string text => text.Length == 0 ? Blank : text,
        bool flag => flag ? Yes : No,
        Enum item => SentenceCase(item.ToString()),
        _ => ValueOf(value),
    };

    /// <summary><c>LinkedByVerification</c> becomes "Linked by verification".</summary>
    public static string SentenceCase(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return name;
        }

        var builder = new StringBuilder(name.Length + 8);
        builder.Append(name[0]);
        for (var i = 1; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c) && (char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1])))
            {
                builder.Append(' ');
            }

            builder.Append(char.ToLowerInvariant(c));
        }

        return builder.ToString();
    }
}
