using System.Text.Json;
using MyMassFuture.Shared.DTOs.Profiles;

namespace MyMassFuture.Application.Services.Profiles;

/// <summary>Reads and writes the JSON columns of the profile entities (RulesJson, ConfigJson, TranslationsJson).</summary>
internal static class ProfileJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string? Write<T>(T? value) where T : class => value is null ? null : JsonSerializer.Serialize(value, Options);

    /// <summary>Null for an empty dictionary, so a column without translations stays NULL.</summary>
    public static string? WriteTranslations<T>(IReadOnlyDictionary<string, T>? value) =>
        value is null || value.Count == 0 ? null : JsonSerializer.Serialize(value, Options);

    public static T? Read<T>(string? json) where T : class =>
        string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<T>(json, Options);

    public static ProfileRuleSet? Rules(string? json) => Read<ProfileRuleSet>(json);

    public static ProfileQuestionConfig Config(string? json) => Read<ProfileQuestionConfig>(json) ?? new ProfileQuestionConfig();

    public static IReadOnlyDictionary<string, TTranslation> Translations<TTranslation>(string? json) =>
        Read<Dictionary<string, TTranslation>>(json) ?? new Dictionary<string, TTranslation>();

    /// <summary>A rule set with no groups is stored as NULL.</summary>
    public static string? WriteRules(ProfileRuleSet? rules) =>
        rules is null || (rules.ShowWhen is null && rules.RequireWhen is null) ? null : Write(rules);
}
