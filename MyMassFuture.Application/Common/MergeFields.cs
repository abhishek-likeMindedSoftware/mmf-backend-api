using System.Net;
using System.Text.RegularExpressions;

namespace MyMassFuture.Application.Common;

/// <summary>
/// <c>{{merge_field}}</c> handling shared by the email composer and the console content editor (02-data-model.md section 9):
/// finding the fields a text uses and replacing them with values, HTML-encoded where the text is HTML.
/// </summary>
public static partial class MergeFields
{
    /// <summary>The term name; used by claim acknowledgments and consents.</summary>
    public const string Term = "term";

    /// <summary>The fields any student-facing content may use: blocks, acknowledgments, consents and the student emails.</summary>
    public static readonly IReadOnlyList<string> Student =
    [
        EmailMergeFields.PreferredName,
        EmailMergeFields.Institution,
        EmailMergeFields.Program,
        Term,
        EmailMergeFields.Deadline,
        EmailMergeFields.ClaimNumber,
        EmailMergeFields.PortalLink,
    ];

    /// <summary>The student fields plus the account email fields (<c>display_name</c>, <c>action_link</c>).</summary>
    public static readonly IReadOnlyList<string> Email = [.. Student, EmailMergeFields.DisplayName, EmailMergeFields.ActionLink];

    /// <summary>
    /// The distinct field names <paramref name="text"/> uses, in order of first use. Any <c>{{name}}</c> counts, so a
    /// misspelled field (<c>{{Institution}}</c>) is reported instead of being left in the text.
    /// </summary>
    public static IReadOnlyList<string> Find(string? text) =>
        string.IsNullOrEmpty(text) ? [] : AnyField().Matches(text).Select(m => m.Groups[1].Value).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>The fields <paramref name="texts"/> use that are not in <paramref name="allowed"/>.</summary>
    public static IReadOnlyList<string> Unknown(IReadOnlyCollection<string> allowed, params string?[] texts) =>
        texts.SelectMany(Find).Distinct(StringComparer.Ordinal).Where(f => !allowed.Contains(f, StringComparer.Ordinal)).ToList();

    /// <summary>
    /// Replaces every field with its value; a field with no value becomes <paramref name="missing"/>'s result (empty by
    /// default). With <paramref name="htmlEncode"/> the values (not the text around them) are HTML-encoded.
    /// </summary>
    public static string Render(
        string text, IReadOnlyDictionary<string, string> values, bool htmlEncode, Func<string, string>? missing = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(values);
        return Pattern().Replace(text, m =>
        {
            var name = m.Groups[1].Value;
            var value = values.TryGetValue(name, out var v) ? v : missing?.Invoke(name) ?? string.Empty;
            return htmlEncode ? WebUtility.HtmlEncode(value) : value;
        });
    }

    [GeneratedRegex(@"\{\{\s*([a-z0-9_]+)\s*\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    [GeneratedRegex(@"\{\{\s*([^{}\s]+)\s*\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex AnyField();
}
