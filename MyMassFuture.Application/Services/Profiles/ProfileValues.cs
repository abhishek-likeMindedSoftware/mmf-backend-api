using System.Collections;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MyMassFuture.Application.Services.Profiles;

/// <summary>
/// One plain shape for profile values and facts, whatever they came from (stored answers, record columns, posted JSON):
/// null, text, a double, a boolean, a list or a text-keyed map. The rule evaluator, the answer validator and the
/// calculator all read values through <see cref="Normalize"/>, so they agree with the TypeScript side, where every value is JSON.
/// </summary>
internal static partial class ProfileValues
{
    public const string AnswerFactPrefix = "answer:";
    public const string DateFormat = "yyyy-MM-dd";

    /// <summary>The fact that holds a question's answer: <c>answer:&lt;key&gt;</c>.</summary>
    public static string AnswerFact(string questionKey) => AnswerFactPrefix + questionKey;

    public static object? Normalize(object? value) => value switch
    {
        null => null,
        JsonElement element => FromJson(element),
        string or bool or double => value,
        int or long or decimal or float or short or byte => Convert.ToDouble(value, CultureInfo.InvariantCulture),
        DateOnly date => FormatDate(date),
        IDictionary map => FromMap(map),
        IEnumerable items => items.Cast<object?>().Select(Normalize).ToList(),
        _ => value.ToString(),
    };

    private static Dictionary<string, object?> FromMap(IDictionary map)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        var entries = map.GetEnumerator();
        while (entries.MoveNext())
        {
            result[Convert.ToString(entries.Key, CultureInfo.InvariantCulture) ?? string.Empty] = Normalize(entries.Value);
        }

        return result;
    }

    public static object? FromJson(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString(),
        JsonValueKind.Number => element.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Array => element.EnumerateArray().Select(FromJson).ToList(),
        JsonValueKind.Object => element.EnumerateObject()
            .GroupBy(p => p.Name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => FromJson(g.Last().Value), StringComparer.Ordinal),
        _ => null,
    };

    public static string FormatDate(DateOnly date) => date.ToString(DateFormat, CultureInfo.InvariantCulture);

    /// <summary>True for a real calendar date written exactly as <c>yyyy-MM-dd</c>.</summary>
    public static bool TryParseDate(string? text, out DateOnly date)
    {
        date = default;
        return text is not null
            && IsoDatePattern().IsMatch(text)
            && DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    [GeneratedRegex("^[0-9]{4}-[0-9]{2}-[0-9]{2}$")]
    private static partial Regex IsoDatePattern();
}
