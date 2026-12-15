using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using MyMassFuture.Application.Services.Profiles;

namespace MyMassFuture.Application.Tests.Profiles;

/// <summary>
/// Runs every case in Documents/docs/mymassfuture/profile-calculation-cases.json, the file the TypeScript
/// evaluateCalculation tests also run (profile-question-types.md section 4). Numbers compare exactly.
/// </summary>
public sealed class ProfileCalculatorTests
{
    private const string CasesFile = "profile-calculation-cases.json";

    public static TheoryData<string> CaseNames() => SharedCaseFile.CaseNames(CasesFile);

    public static TheoryData<string> ParseErrors()
    {
        var data = new TheoryData<string>();
        foreach (var expression in SharedCaseFile.Load(CasesFile).GetProperty("parseErrors").EnumerateArray())
        {
            data.Add(expression.GetString()!);
        }

        return data;
    }

    [Fact]
    public void The_shared_file_has_cases()
    {
        SharedCaseFile.Cases(CasesFile).Should().HaveCountGreaterThan(60);
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Matches_the_shared_case(string name)
    {
        var file = SharedCaseFile.Load(CasesFile);
        var today = DateOnly.ParseExact(file.GetProperty("today").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var testCase = SharedCaseFile.Cases(CasesFile)[name];
        var facts = testCase.GetProperty("facts").EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value);
        var parsed = ProfileCalculator.Parse(testCase.GetProperty("expression").GetString());
        parsed.Error.Should().BeNull();

        var value = ProfileCalculator.Evaluate(parsed.Node!, facts, today);
        if (testCase.TryGetProperty("resultType", out var resultType))
        {
            var decimals = testCase.TryGetProperty("decimals", out var d) ? d.GetInt32() : (int?)null;
            value = ProfileCalculator.Convert(value, resultType.GetString(), decimals);
        }

        var expected = testCase.GetProperty("expected");
        switch (expected.ValueKind)
        {
            case JsonValueKind.Null:
                value.Should().BeNull("{0}", name);
                break;
            case JsonValueKind.Number:
                value.Should().BeOfType<double>().Which.Should().Be(expected.GetDouble(), "{0}", name);
                break;
            case JsonValueKind.String:
                value.Should().Be(expected.GetString(), "{0}", name);
                break;
            default:
                value.Should().Be(expected.GetBoolean(), "{0}", name);
                break;
        }
    }

    [Theory]
    [MemberData(nameof(ParseErrors))]
    public void Refuses_what_does_not_parse(string expression)
    {
        var parsed = ProfileCalculator.Parse(expression);

        parsed.Node.Should().BeNull();
        parsed.Error.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Lists_the_names_it_reads()
    {
        var parsed = ProfileCalculator.Parse("if({household_size} > 0, {household_income} / {household_size}, {student.graduationYear})");

        ProfileCalculator.References(parsed.Node!).Should().Equal("household_size", "household_income", "student.graduationYear");
    }

    [Theory]
    [InlineData(1e21, "1e+21")]
    [InlineData(1e16, "10000000000000000")]
    [InlineData(1.5e-7, "1.5e-7")]
    [InlineData(0.000001, "0.000001")]
    [InlineData(-1234.5, "-1234.5")]
    public void Writes_numbers_as_javascript_does(double value, string text)
    {
        ProfileCalculator.FormatNumber(value).Should().Be(text);
    }

    [Fact]
    public void An_expression_over_the_limit_does_not_parse()
    {
        ProfileCalculator.Parse(new string('1', ProfileCalculator.ExpressionMaxLength + 1)).Error.Should().NotBeNull();
    }
}
