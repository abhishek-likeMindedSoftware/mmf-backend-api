using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using MyMassFuture.Application.Services.Profiles;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Profiles;

/// <summary>
/// Runs every case in Documents/docs/mymassfuture/profile-answer-cases.json, the file the TypeScript validateAnswer tests
/// also run (profile-question-types.md section 3).
/// </summary>
public sealed class ProfileAnswerValidatorTests
{
    private const string CasesFile = "profile-answer-cases.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static TheoryData<string> CaseNames() => SharedCaseFile.CaseNames(CasesFile);

    [Fact]
    public void The_shared_file_has_cases()
    {
        SharedCaseFile.Cases(CasesFile).Should().HaveCountGreaterThan(80);
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Matches_the_shared_case(string name)
    {
        var file = SharedCaseFile.Load(CasesFile);
        var today = DateOnly.ParseExact(file.GetProperty("today").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var testCase = SharedCaseFile.Cases(CasesFile)[name];
        var question = testCase.GetProperty("question");
        var type = Enum.Parse<ProfileFieldType>(question.GetProperty("fieldType").GetString()!);
        var config = question.GetProperty("config").Deserialize<ProfileQuestionConfig>(Json);
        var choices = question.TryGetProperty("choices", out var list) ? list.EnumerateArray().Select(c => c.GetString()!).ToList() : null;
        object? value = testCase.TryGetProperty("value", out var v) ? v : null;
        var facts = testCase.TryGetProperty("facts", out var f)
            ? f.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value)
            : new Dictionary<string, object?>();
        var expected = testCase.GetProperty("expected").EnumerateArray().Select(c => c.GetString()!).ToList();

        var codes = ProfileAnswerValidator.Validate(type, config, choices, value, testCase.GetProperty("required").GetBoolean(), facts, today);

        codes.Should().Equal(expected, "codes for {0}", name);
    }

    [Fact]
    public void Plain_values_validate_like_json()
    {
        var today = new DateOnly(2027, 3, 14);
        var empty = new Dictionary<string, object?>();
        var address = new Dictionary<string, string?> { ["line1"] = "12 Example St", ["city"] = "Lawrence", ["state"] = "MA", ["postalCode"] = "01841" };

        ProfileAnswerValidator.Validate(ProfileFieldType.Currency, new ProfileQuestionConfig(), null, 1200m, true, empty, today).Should().BeEmpty();
        ProfileAnswerValidator.Validate(ProfileFieldType.Ranking, new ProfileQuestionConfig(), ["A", "B"], new[] { "B", "A" }, true, empty, today).Should().BeEmpty();
        ProfileAnswerValidator.Validate(ProfileFieldType.Address, new ProfileQuestionConfig(), null, address, true, empty, today).Should().BeEmpty();
    }

    [Fact]
    public void A_pattern_that_runs_too_long_counts_as_not_matching()
    {
        var config = new ProfileQuestionConfig { Pattern = "(a+)+b", MaxLength = 500 };

        ProfileAnswerValidator.Validate(ProfileFieldType.ShortText, config, null, new string('a', 499), false,
            new Dictionary<string, object?>(), new DateOnly(2027, 3, 14)).Should().Contain("pattern");
    }
}
