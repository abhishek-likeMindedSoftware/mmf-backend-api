using System.Text.Json;
using FluentAssertions;
using MyMassFuture.Application.Services.Profiles;
using MyMassFuture.Shared.DTOs.Profiles;

namespace MyMassFuture.Application.Tests.Profiles;

/// <summary>
/// Runs every case in Documents/docs/mymassfuture/profile-rule-cases.json, the file the TypeScript evaluator tests also run,
/// so the API and the front ends agree on show and require rules (03-business-rules.md section 2.1).
/// </summary>
public sealed class ProfileRuleEvaluatorTests
{
    private const string CasesFile = "profile-rule-cases.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static TheoryData<string> CaseNames() => SharedCaseFile.CaseNames(CasesFile);

    [Fact]
    public void The_shared_file_has_cases()
    {
        LoadCases().Should().HaveCountGreaterThan(10);
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Matches_the_shared_case(string name)
    {
        var testCase = LoadCases()[name];

        var facts = testCase.GetProperty("facts").EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.Clone());
        var rulesElement = testCase.GetProperty("rules");
        var rules = rulesElement.ValueKind == JsonValueKind.Null ? null : rulesElement.Deserialize<ProfileRuleSet>(Json);
        var baseRequired = testCase.GetProperty("baseRequired").GetBoolean();
        var expected = testCase.GetProperty("expected");

        ProfileRuleEvaluator.IsVisible(rules, facts).Should().Be(expected.GetProperty("visible").GetBoolean(), "visible for {0}", name);
        ProfileRuleEvaluator.IsRequired(rules, baseRequired, facts).Should().Be(expected.GetProperty("required").GetBoolean(), "required for {0}", name);
    }

    [Fact]
    public void Plain_values_work_as_facts_too()
    {
        var rules = new ProfileRuleSet(
            new ProfileConditionGroup("all", [new ProfileCondition("student.graduationYear", "gte", JsonDocument.Parse("2027").RootElement)]),
            new ProfileConditionGroup(null, [new ProfileCondition("answer:support_needs", "contains", JsonDocument.Parse("\"TUTORING\"").RootElement)]));
        var facts = new Dictionary<string, object?>
        {
            ["student.graduationYear"] = 2027,
            ["answer:support_needs"] = new[] { "TUTORING" },
        };

        ProfileRuleEvaluator.IsVisible(rules, facts).Should().BeTrue();
        ProfileRuleEvaluator.IsRequired(rules, false, facts).Should().BeTrue();
    }

    private static Dictionary<string, JsonElement> LoadCases() => SharedCaseFile.Cases(CasesFile);
}
