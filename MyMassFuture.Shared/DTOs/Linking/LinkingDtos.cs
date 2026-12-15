namespace MyMassFuture.Shared.DTOs.Linking;

/// <summary><c>POST /api/portal/link/find</c> (STUDENT_GUARDIAN_PORTAL_PLAN.md section 8.2).</summary>
public sealed record FindRecordRequest(string FirstName, string LastName, DateOnly DateOfBirth, string Email);

/// <summary><c>Matched</c>, <c>NoMatch</c>, or <c>HelpRequired</c> once the account has used its searches.</summary>
public sealed record FindRecordResponse(string Result, FindRecordMatchDto? Match, int AttemptsLeft)
{
    public const string Matched = "Matched";
    public const string NoMatch = "NoMatch";
    public const string HelpRequired = "HelpRequired";
}

/// <summary>Masked details of the one record found: "Maya S.", the high school, the class year and the SASID's last four.</summary>
public sealed record FindRecordMatchDto(string MaskedName, string HighSchool, int ClassYear, string SasidLast4);

/// <summary>One identity question set; every question has 4 choices plus "None of these".</summary>
public sealed record IdentityQuestionSetDto(Guid AttemptId, IReadOnlyList<IdentityQuestionDto> Questions);

public sealed record IdentityQuestionDto(string Code, string Prompt, IReadOnlyList<string> Choices);

/// <summary>The student's choices. They are compared in memory and never stored or logged.</summary>
public sealed record VerifyIdentityRequest(Guid AttemptId, IReadOnlyList<IdentityAnswerDto> Answers);

public sealed record IdentityAnswerDto(string Code, string Choice);

/// <summary>
/// <c>Passed</c> (linked: refresh the session for a token with <c>student_id</c>), <c>Failed</c> or <c>Locked</c>,
/// with the sets left.
/// </summary>
public sealed record VerifyIdentityResponse(string Result, int SetsLeft)
{
    public const string Passed = "Passed";
    public const string Failed = "Failed";
    public const string Locked = "Locked";
}

/// <summary><c>GET /api/portal/link/summary</c>: the Record linked page.</summary>
public sealed record LinkSummaryDto(string DisplayName, int OfferCount, DateTime ClaimDeadlineAt, bool IsUnder18);
