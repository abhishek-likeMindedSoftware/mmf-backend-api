using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Students;

/// <summary><c>GET /api/console/students/{id}</c>: the Student 360 header (DHE_CONSOLE_PLAN.md section 8.2).</summary>
public sealed class Student360Dto
{
    public Guid Id { get; init; }
    public string FirstName { get; init; } = string.Empty;
    public string? MiddleName { get; init; }
    public string LastName { get; init; } = string.Empty;
    public string? PreferredName { get; init; }
    public string SasidLast4 { get; init; } = string.Empty;
    public DateOnly DateOfBirth { get; init; }

    /// <summary>Whole years on today's Eastern date.</summary>
    public int Age { get; init; }
    public bool IsUnder18 { get; init; }
    public string HighSchool { get; init; } = string.Empty;
    public string District { get; init; } = string.Empty;
    public int ClassYear { get; init; }
    public LinkStatus LinkStatus { get; init; }
    public string? LinkedAccountEmail { get; init; }
    public DateTime? LinkedAt { get; init; }
    public int CompletenessPercent { get; init; }
    public StudentCountsDto Counts { get; init; } = new(0, 0, 0, 0, 0, 0);

    /// <summary>The student's submitted claim (Submitted, Delivered or Acknowledged), the one Withdraw claim acts on; null when none.</summary>
    public string? SubmittedClaimNumber { get; init; }

    /// <summary>The newest link invitation while the record has no account; null once linked or when none was sent.</summary>
    public StudentInvitationSummaryDto? Invitation { get; init; }

    /// <summary>Unlock, LinkToStudent and Unlink, each with whether the caller may use it now and why not.</summary>
    public IReadOnlyList<ActionStateDto> Actions { get; init; } = [];
}

/// <summary>
/// A record's newest link invitation. <see cref="Accepted"/> means the student created their account from it but has not yet
/// found the record and answered the identity questions, so the record is still not linked.
/// </summary>
public sealed record StudentInvitationSummaryDto(string Status, string Email, DateTime SentAt, DateTime ExpiresAt, DateTime? AcceptedAt)
{
    public const string Sent = "Sent";
    public const string Accepted = "Accepted";
    public const string Expired = "Expired";
}

/// <summary>The counts on the Student 360 tabs.</summary>
public sealed record StudentCountsDto(int Offers, int Claims, int OpenTasks, int Documents, int OpenThreads, int OpenCorrections);

/// <summary>A short student card, embedded in a work item (DHE_CONSOLE_PLAN.md section 8.2).</summary>
public sealed class StudentSummaryDto
{
    public Guid Id { get; init; }
    public string DisplayName { get; init; } = string.Empty;
    public string SasidLast4 { get; init; } = string.Empty;
    public string HighSchool { get; init; } = string.Empty;
    public int ClassYear { get; init; }
    public LinkStatus LinkStatus { get; init; }
    public bool IsUnder18 { get; init; }
    public int OfferCount { get; init; }

    /// <summary>The latest claim that is not withdrawn; null when there is none.</summary>
    public StudentClaimDto? Claim { get; init; }
}

/// <summary>One linking step attempt. Never holds identity question answers.</summary>
public sealed class LinkAttemptDto
{
    public Guid Id { get; init; }
    public DateTime OccurredAt { get; init; }
    public string AccountEmail { get; init; } = string.Empty;
    public LinkStep Step { get; init; }
    public string? EnteredFirstName { get; init; }
    public string? EnteredLastName { get; init; }
    public DateOnly? EnteredDateOfBirth { get; init; }
    public StudentRef? Candidate { get; init; }
    public IReadOnlyList<string> QuestionCodesAsked { get; init; } = [];
    public LinkResult Result { get; init; }
    public int FailedSetCount { get; init; }
}

/// <summary><c>GET /api/console/students/{id}/linking</c>: the Linking tab of Student 360.</summary>
public sealed record StudentLinkingTabDto(
    LinkStatus LinkStatus,
    string? LinkedAccountEmail,
    int FailedSetCount,
    IReadOnlyList<LinkAttemptDto> Attempts,
    IReadOnlyList<IdentityAnswerKeyDto> IdentityAnswers);

/// <summary>
/// One active identity question with the right answer worked out from the record, as the student must pick it (DHE staff only,
/// so they can help a student on the phone). <c>Answer</c> is null when the record has no value: the portal skips that question.
/// </summary>
public sealed record IdentityAnswerKeyDto(string Code, string Prompt, bool IsSchoolHistory, string? Answer);

/// <summary>Links a record to the account of one of its sign-in attempts, with the reason the audit log keeps.</summary>
public sealed record LinkStudentRequest(Guid LinkAttemptId, string Reason);

/// <summary>When the claim confirmation email was sent again.</summary>
public sealed record ConfirmationSentDto(DateTime SentAt);

/// <summary>A five-minute, read-only "View as student" token; the console opens <c>{portal}/preview?token=...</c>.</summary>
public sealed record PreviewTokenDto(string Token, DateTime ExpiresAt);

/// <summary>
/// "Impersonate": the portal address the console opens in a new tab. It carries a single-use code in the fragment
/// (never sent to a server or kept in logs) that works until <see cref="ExpiresAt"/>.
/// </summary>
public sealed record ImpersonationStartDto(string Url, DateTime ExpiresAt);
