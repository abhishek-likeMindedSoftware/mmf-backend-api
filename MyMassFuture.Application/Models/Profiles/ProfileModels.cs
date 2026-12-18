using MyMassFuture.Core.Entities;

namespace MyMassFuture.Application.Models.Profiles;

/// <summary>
/// Every profile template, section and question with their placements, plus answer and submission counts. Profile
/// configuration is a small set of rows written by administrators (tens, not thousands), so the services work on the
/// whole catalog: it is loaded in a handful of queries and keeps "used in", rule order and scope checks simple and exact.
/// </summary>
public sealed class ProfileCatalog
{
    public required IReadOnlyList<ProfileTemplate> Templates { get; init; }
    public required IReadOnlyList<ProfileSection> Sections { get; init; }
    public required IReadOnlyList<ProfileQuestion> Questions { get; init; }

    /// <summary>Answers per question id (questions with none are missing).</summary>
    public required IReadOnlyDictionary<Guid, int> AnswerCounts { get; init; }

    /// <summary>Submissions per template id.</summary>
    public required IReadOnlyDictionary<Guid, int> SubmissionCounts { get; init; }
}

/// <summary>An active LookupCategory with its name and its active LookupValue rows in order (empty when it has none yet).</summary>
public sealed record ChoiceCategoryView(string Code, string Name, IReadOnlyList<ChoiceView> Choices);

public sealed record ChoiceView(string Code, string Label);

/// <summary>An active high school, as Student 360 Edit record needs it.</summary>
public sealed record HighSchoolRef(Guid Id, string Name);

/// <summary>What a student's form preview needs: the record's columns, profile answers and repeatable entries.</summary>
public sealed class StudentFormData
{
    public required Student Student { get; init; }
    public required string HighSchoolName { get; init; }

    /// <summary>The DESE organization code of the student's high school (Student 360 Edit record).</summary>
    public string HighSchoolCode { get; init; } = string.Empty;
    public required IReadOnlyList<ProfileAnswer> Answers { get; init; }
    public required IReadOnlyList<ProfileSectionEntry> Entries { get; init; }
}
