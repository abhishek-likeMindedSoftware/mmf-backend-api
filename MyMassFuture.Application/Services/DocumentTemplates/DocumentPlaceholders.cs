using System.Text.RegularExpressions;

namespace MyMassFuture.Application.Services.DocumentTemplates;

/// <summary>
/// The square bracket placeholder convention of DOCX letter templates (<c>[Claim Number]</c>), copied from axcces-manager
/// <c>LetterTemplateMergeFields</c>: a name that starts with a letter, with no nested brackets, quotes, backslashes or line
/// breaks, up to <see cref="MaxNameLength"/> characters. Check boxes such as <c>[ ]</c> never match.
/// </summary>
public static partial class DocumentPlaceholders
{
    /// <summary>Longest placeholder name accepted.</summary>
    public const int MaxNameLength = 80;

    /// <summary>A placeholder; group 1 is the name. The DevExpress renderer finds and replaces placeholders with the same pattern.</summary>
    public static Regex Pattern { get; } = PlaceholderRegex();

    /// <summary>Trims the name and collapses inner whitespace, as it is compared and stored.</summary>
    public static string NormalizeName(string? name) => WhitespaceRegex().Replace(name ?? string.Empty, " ").Trim();

    /// <summary>The distinct placeholder names in <paramref name="text"/>, normalized, in alphabetical order.</summary>
    public static IReadOnlyList<string> NamesIn(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        return Pattern.Matches(text)
            .Select(m => NormalizeName(m.Groups[1].Value))
            .Where(n => n.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>The written form of a name: <c>[Name]</c>.</summary>
    public static string Bracketed(string name) => $"[{name}]";

    // {0,79}: MaxNameLength - 1 characters after the first letter (an attribute argument must be a literal).
    [GeneratedRegex(@"\[[ \t]*([A-Za-z][^\[\]""\\\r\n]{0,79}?)[ \t]*\]", RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderRegex();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespaceRegex();
}
