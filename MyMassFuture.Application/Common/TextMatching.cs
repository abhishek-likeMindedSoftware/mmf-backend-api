using System.Globalization;
using System.Text;

namespace MyMassFuture.Application.Common;

/// <summary>Comparisons that ignore case, accents and extra spaces, for names and answers people type or pick.</summary>
public static class TextMatching
{
    /// <summary>
    /// <paramref name="value"/> in upper case without accents, with runs of white space as one space and no leading or
    /// trailing space: "  José  Ortíz " becomes "JOSE ORTIZ".
    /// </summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var lastWasSpace = false;
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                if (!lastWasSpace)
                {
                    builder.Append(' ');
                }

                lastWasSpace = true;
                continue;
            }

            builder.Append(char.ToUpperInvariant(c));
            lastWasSpace = false;
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>True when both values are the same after <see cref="Normalize"/>, and not empty.</summary>
    public static bool AreEquivalent(string? left, string? right)
    {
        var normalized = Normalize(left);
        return normalized.Length > 0 && normalized == Normalize(right);
    }
}
