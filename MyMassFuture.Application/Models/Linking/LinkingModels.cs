using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Models.Linking;

/// <summary>A student with the entered date of birth, before the names are compared (in memory, accent-insensitive).</summary>
public sealed record LinkCandidate(Guid Id, string FirstName, string LastName, LinkStatus LinkStatus, Guid? UserId, bool IsActive);

/// <summary>The program settings that drive linking (03-business-rules.md sections 1.2 and 1.3).</summary>
public sealed record LinkingSettings(int FindRecordMaxAttempts, int IdentityQuestionsPerSet, int IdentityMaxFailedSets);

/// <summary>An active identity question of the pool.</summary>
public sealed record IdentityQuestionView(string Code, string Prompt, string SourceField, bool IsSchoolHistory, string DistractorRule, int ChoiceCount);

/// <summary>The student facts identity questions are answered from. Read for the check only; never stored or logged.</summary>
public sealed class IdentityFacts
{
    public Guid StudentId { get; init; }
    public string FirstName { get; init; } = string.Empty;
    public string LastName { get; init; } = string.Empty;
    public string? PreferredName { get; init; }
    public string HighSchool { get; init; } = string.Empty;
    public string District { get; init; } = string.Empty;
    public string HighSchoolCity { get; init; } = string.Empty;
    public int GraduationYear { get; init; }
    public string? MiddleSchoolName { get; init; }
    public string AddressLine1 { get; init; } = string.Empty;
    public string City { get; init; } = string.Empty;
    public string? MobilePhone { get; init; }
    public string Sasid { get; init; } = string.Empty;
    public DateOnly DateOfBirth { get; init; }
    public LinkStatus LinkStatus { get; init; }
    public Guid? UserId { get; init; }
}

/// <summary>Real reference values of the same kind as the right answers, for the distractors (never including the student's own).</summary>
public sealed class DistractorPool
{
    public IReadOnlyList<string> HighSchoolsInDistrict { get; init; } = [];
    public IReadOnlyList<string> HighSchoolsNearby { get; init; } = [];
    public IReadOnlyList<string> MiddleSchools { get; init; } = [];
    public IReadOnlyList<string> AddressesInCity { get; init; } = [];
    public IReadOnlyList<string> Cities { get; init; } = [];
}

/// <summary>A student's figures for the portal's Record linked page.</summary>
public sealed record LinkSummaryView(string FirstName, string? PreferredName, DateOnly DateOfBirth, int OfferCount, DateTime? ClaimDeadlineAt);
