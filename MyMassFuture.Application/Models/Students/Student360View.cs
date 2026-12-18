using MyMassFuture.Shared.DTOs.Students;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Models.Students;

/// <summary>A student's Student 360 header and counts, read in one query; the service adds age and actions.</summary>
public sealed class Student360View
{
    public Guid Id { get; init; }
    public string FirstName { get; init; } = string.Empty;
    public string? MiddleName { get; init; }
    public string LastName { get; init; } = string.Empty;
    public string? PreferredName { get; init; }
    public string Sasid { get; init; } = string.Empty;
    public DateOnly DateOfBirth { get; init; }
    public string HighSchool { get; init; } = string.Empty;
    public string District { get; init; } = string.Empty;
    public int ClassYear { get; init; }
    public LinkStatus LinkStatus { get; init; }
    public Guid? UserId { get; init; }
    public string? LinkedAccountEmail { get; init; }
    public DateTime? LinkedAt { get; init; }
    public int CompletenessPercent { get; init; }
    public StudentCountsDto Counts { get; init; } = new(0, 0, 0, 0, 0, 0);

    /// <summary>The submitted claim (Submitted, Delivered or Acknowledged), newest first; null when none.</summary>
    public string? SubmittedClaimNumber { get; init; }

    /// <summary>The last moment that claim can be withdrawn: its term's change-selection deadline, or the claim deadline.</summary>
    public DateTime? SubmittedClaimChangeDeadline { get; init; }
}

/// <summary>A student's newest link invitation; the service works out its status.</summary>
public sealed record StudentInvitationView(string Email, DateTime SentAt, DateTime ExpiresAt, DateTime? AcceptedAt, DateTime? RevokedAt);

/// <summary>The embedded student card of a work item, before the age is worked out.</summary>
public sealed class StudentCardView
{
    public Guid Id { get; init; }
    public string FirstName { get; init; } = string.Empty;
    public string LastName { get; init; } = string.Empty;
    public string? PreferredName { get; init; }
    public string Sasid { get; init; } = string.Empty;
    public DateOnly DateOfBirth { get; init; }
    public string HighSchool { get; init; } = string.Empty;
    public int ClassYear { get; init; }
    public LinkStatus LinkStatus { get; init; }
    public int OfferCount { get; init; }
    public string? ClaimNumber { get; init; }
    public ClaimStatus? ClaimStatus { get; init; }
}
