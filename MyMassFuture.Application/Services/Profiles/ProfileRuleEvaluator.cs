using MyMassFuture.Shared.DTOs.Profiles;

namespace MyMassFuture.Application.Services.Profiles;

/// <summary>
/// Evaluates show and require rules (03-business-rules.md section 2.1), the same way as the TypeScript evaluator in
/// <c>@mmf/shared</c>: both run every case in <c>Documents/docs/mymassfuture/profile-rule-cases.json</c>. A missing fact
/// counts as blank; <c>match</c> defaults to all; a group with no conditions matches.
/// </summary>
public static class ProfileRuleEvaluator
{
    /// <summary>Whether a section or question with <paramref name="rules"/> shows.</summary>
    public static bool IsVisible(ProfileRuleSet? rules, IReadOnlyDictionary<string, object?> facts) =>
        rules?.ShowWhen is null || Matches(rules.ShowWhen, facts);

    /// <summary>Visible and (required by its placement, or its requireWhen group matches). Hidden is never required.</summary>
    public static bool IsRequired(ProfileRuleSet? rules, bool baseRequired, IReadOnlyDictionary<string, object?> facts) =>
        IsVisible(rules, facts) && (baseRequired || (rules?.RequireWhen is { } group && Matches(group, facts)));

    public static bool Matches(ProfileConditionGroup group, IReadOnlyDictionary<string, object?> facts)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (group.Conditions.Count == 0)
        {
            return true;
        }

        var any = string.Equals(group.Match, "any", StringComparison.Ordinal);
        return any
            ? group.Conditions.Any(c => Holds(c, facts))
            : group.Conditions.All(c => Holds(c, facts));
    }

    /// <summary>
    /// True when a value counts as answered: not null, not blank text, not an empty list, and not a map (an address or
    /// a matrix) whose every part is unanswered.
    /// </summary>
    public static bool IsFilled(object? value) => Filled(Normalize(value));

    private static bool Filled(object? value) => value switch
    {
        null => false,
        string text => !string.IsNullOrWhiteSpace(text),
        IReadOnlyList<object?> list => list.Count > 0,
        IReadOnlyDictionary<string, object?> map => map.Values.Any(Filled),
        _ => true,
    };

    private static bool Holds(ProfileCondition condition, IReadOnlyDictionary<string, object?> facts)
    {
        var fact = Normalize(facts.TryGetValue(condition.Fact, out var raw) ? raw : null);
        var expected = condition.Value is { } element ? Normalize(element) : null;
        return condition.Op switch
        {
            "isTrue" => fact is true,
            "isFalse" => fact is false,
            "isFilled" => IsFilled(fact),
            "isBlank" => !IsFilled(fact),
            "eq" => AreEqual(fact, expected),
            "neq" => !AreEqual(fact, expected),
            "gt" => Compare(fact, expected) is > 0,
            "gte" => Compare(fact, expected) is >= 0,
            "lt" => Compare(fact, expected) is < 0,
            "lte" => Compare(fact, expected) is <= 0,
            "in" => expected is IReadOnlyList<object?> options && options.Any(option => AreEqual(fact, option)),
            "contains" => fact is IReadOnlyList<object?> values && values.Any(item => AreEqual(item, expected)),
            _ => false,
        };
    }

    private static bool AreEqual(object? left, object? right) => (left, right) switch
    {
        (double a, double b) => a.Equals(b),
        (string a, string b) => string.Equals(a, b, StringComparison.Ordinal),
        (bool a, bool b) => a == b,
        _ => false,
    };

    private static int? Compare(object? left, object? right) =>
        left is double a && right is double b ? a.CompareTo(b) : null;

    private static object? Normalize(object? value) => ProfileValues.Normalize(value);
}
