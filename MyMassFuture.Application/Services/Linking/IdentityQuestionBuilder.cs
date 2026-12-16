using System.Globalization;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Models.Linking;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Linking;

namespace MyMassFuture.Application.Services.Linking;

/// <summary>
/// Builds identity question sets and checks answers (03-business-rules.md section 1.3). Pure: the right answers are worked
/// out from the student's record each time and never stored; the caller supplies the facts, the distractor pool and the random
/// source that picks the questions. A question's choices are the same in every set for the same student, so asking for many
/// sets never narrows down the right answer.
/// </summary>
public static class IdentityQuestionBuilder
{
    public const string NoneOfThese = "None of these";

    private const int PhoneSuffixLength = 4;
    private const int YearSpread = 2;
    private const int RandomDigitTries = 50;

    /// <summary>
    /// A set of up to <paramref name="perSet"/> questions with at least one school history question; questions whose source field
    /// is empty, or that lack enough real distractors, are skipped. Null when no school history question can be asked.
    /// </summary>
    public static IReadOnlyList<IdentityQuestionDto>? Build(
        IReadOnlyList<IdentityQuestionView> pool, IdentityFacts facts, DistractorPool distractors, int perSet, Random random)
    {
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(distractors);
        ArgumentNullException.ThrowIfNull(random);

        var built = new List<(IdentityQuestionView Question, IdentityQuestionDto Dto)>();
        foreach (var question in pool.OrderBy(_ => random.Next()))
        {
            if (Choices(question, facts, distractors, new Random(StableSeed(facts.StudentId, question.Code))) is { } choices)
            {
                built.Add((question, new IdentityQuestionDto(question.Code, question.Prompt, choices)));
            }
        }

        var school = built.FirstOrDefault(b => b.Question.IsSchoolHistory);
        if (school.Dto is null)
        {
            return null;
        }

        return built
            .Where(b => b.Dto != school.Dto)
            .Take(Math.Max(0, perSet - 1))
            .Prepend(school)
            .OrderBy(_ => random.Next())
            .Select(b => b.Dto)
            .ToList();
    }

    /// <summary>True only when every asked question has its right answer chosen. Never says which one was wrong.</summary>
    public static bool AllRight(IReadOnlyList<IdentityQuestionView> asked, IdentityFacts facts, IReadOnlyList<IdentityAnswerDto> answers)
    {
        ArgumentNullException.ThrowIfNull(asked);
        ArgumentNullException.ThrowIfNull(answers);
        if (asked.Count == 0)
        {
            return false;
        }

        foreach (var question in asked)
        {
            var right = RightAnswer(question.SourceField, facts);
            var chosen = answers.FirstOrDefault(a => string.Equals(a.Code, question.Code, StringComparison.Ordinal))?.Choice;
            if (right is null || chosen is null || !TextMatching.AreEquivalent(right, chosen))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The right answer for a question's source field, as shown among the choices; null when the field is empty.</summary>
    public static string? RightAnswer(string sourceField, IdentityFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var value = sourceField switch
        {
            IdentityQuestionSources.HighSchool => facts.HighSchool,
            IdentityQuestionSources.MiddleSchoolName => facts.MiddleSchoolName,
            IdentityQuestionSources.GraduationYear => facts.GraduationYear > 0 ? facts.GraduationYear.ToString(CultureInfo.InvariantCulture) : null,
            IdentityQuestionSources.AddressLine1 => StreetName(facts.AddressLine1),
            IdentityQuestionSources.City => facts.City,
            IdentityQuestionSources.MobilePhone => PhoneSuffix(facts.MobilePhone),
            _ => null,
        };
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>The street of an address line without the house number: "12 Elm Street" → "Elm Street".</summary>
    public static string? StreetName(string? addressLine)
    {
        if (string.IsNullOrWhiteSpace(addressLine))
        {
            return null;
        }

        var parts = addressLine.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 2 && parts[0].Any(char.IsAsciiDigit) ? parts[1].Trim() : addressLine.Trim();
    }

    /// <summary>A seed that is the same in every process for the same student and question (string hashes are not).</summary>
    private static int StableSeed(Guid studentId, string code)
    {
        var seed = studentId.GetHashCode();
        foreach (var c in code)
        {
            seed = unchecked((seed * 31) + c);
        }

        return seed;
    }

    private static string? PhoneSuffix(string? phone)
    {
        var digits = new string((phone ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        return digits.Length >= PhoneSuffixLength ? digits[^PhoneSuffixLength..] : null;
    }

    private static IReadOnlyList<string>? Choices(IdentityQuestionView question, IdentityFacts facts, DistractorPool pool, Random random)
    {
        var right = RightAnswer(question.SourceField, facts);
        if (right is null)
        {
            return null;
        }

        var wanted = Math.Max(1, question.ChoiceCount - 1);
        IEnumerable<string> candidates = question.DistractorRule switch
        {
            IdentityQuestionSources.SameDistrictHighSchools => pool.HighSchoolsInDistrict.OrderBy(_ => random.Next()).Concat(pool.HighSchoolsNearby.OrderBy(_ => random.Next())),
            IdentityQuestionSources.NearbyMiddleSchools => pool.MiddleSchools.OrderBy(_ => random.Next()),
            IdentityQuestionSources.SameCityStreets => pool.AddressesInCity.Select(StreetName).OfType<string>().OrderBy(_ => random.Next()),
            IdentityQuestionSources.NearbyCities => pool.Cities.OrderBy(_ => random.Next()),
            IdentityQuestionSources.AdjacentYears => AdjacentYears(facts.GraduationYear).OrderBy(_ => random.Next()),
            IdentityQuestionSources.RandomDigits => RandomDigits(random),
            _ => [],
        };

        var picked = new List<string>(wanted);
        var seen = new HashSet<string>(StringComparer.Ordinal) { TextMatching.Normalize(right) };
        foreach (var candidate in candidates)
        {
            if (picked.Count == wanted)
            {
                break;
            }

            if (!string.IsNullOrWhiteSpace(candidate) && seen.Add(TextMatching.Normalize(candidate)))
            {
                picked.Add(candidate.Trim());
            }
        }

        if (picked.Count < wanted)
        {
            return null;
        }

        return picked.Append(right).OrderBy(_ => random.Next()).Append(NoneOfThese).ToList();
    }

    private static IEnumerable<string> AdjacentYears(int year)
    {
        for (var offset = 1; offset <= YearSpread; offset++)
        {
            yield return (year - offset).ToString(CultureInfo.InvariantCulture);
            yield return (year + offset).ToString(CultureInfo.InvariantCulture);
        }
    }

    private static IEnumerable<string> RandomDigits(Random random)
    {
        // Bounded: the caller stops after the few it needs, and duplicates are skipped there.
        for (var i = 0; i < RandomDigitTries; i++)
        {
            yield return random.Next(0, 10_000).ToString("D4", CultureInfo.InvariantCulture);
        }
    }
}
