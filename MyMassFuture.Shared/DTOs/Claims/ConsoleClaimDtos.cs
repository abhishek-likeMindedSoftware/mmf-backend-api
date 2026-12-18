using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Claims;

/// <summary>A row of the console Claims grid (<c>GET /api/console/claims</c>). <c>StudentId</c> is null for a college user (they have no Student 360).</summary>
public sealed class ClaimListRowDto
{
    public Guid Id { get; init; }
    public string ClaimNumber { get; init; } = string.Empty;
    public Guid? StudentId { get; init; }
    public string StudentName { get; init; } = string.Empty;
    public string SasidLast4 { get; init; } = string.Empty;
    public string HighSchool { get; init; } = string.Empty;
    public string Institution { get; init; } = string.Empty;
    public string Program { get; init; } = string.Empty;
    public HousingInterest? Housing { get; init; }
    public ClaimStatus Status { get; init; }
    public DateTime? SubmittedAt { get; init; }
}

/// <summary>
/// The student on a claim. <see cref="StudentId"/> (the link to Student 360) is null for a college user; <see cref="RequestStudentId"/> is
/// always set, so a college can ask this student for a document from the claim page (the API checks the claim or offer again on create).
/// </summary>
public sealed record ConsoleClaimStudentDto(
    Guid? StudentId, string FirstName, string LastName, string? PreferredName, string SasidLast4, string? Email, string? MobilePhone, string HighSchool, int ClassYear,
    Guid RequestStudentId);

public sealed record ConsoleClaimAnswerDto(string Section, string Question, string Answer);

public sealed record ConsoleClaimAcknowledgmentDto(string Title, int Version, DateTime AcceptedAt);

public sealed record ConsoleClaimEventDto(ClaimEventType Type, string Summary, ActorType Actor, DateTime OccurredAt);

/// <summary>A delivery of the claim to its college (the claim page links to <c>/deliveries/{id}</c>).</summary>
public sealed record ConsoleClaimDeliveryDto(Guid Id, DeliveryAction Action, DeliveryStatus Status, int AttemptCount, DateTime? LastAttemptAt, DateTime CreatedAt);

/// <summary>One claim as the console shows it. <c>CanAcknowledge</c> is true for the claim's own college while it is waiting.</summary>
public sealed record ConsoleClaimDetailDto(
    string ClaimNumber,
    ClaimStatus Status,
    ConsoleClaimStudentDto Student,
    string Institution,
    Guid InstitutionId,
    string Term,
    string? Program,
    bool ProgramUndecided,
    HousingInterest? Housing,
    bool AccommodationFlag,
    bool LlcInterest,
    string? TypedName,
    string? ContactEmail,
    string? ContactMobilePhone,
    bool ContactSmsOptIn,
    bool RequiresGuardianConsent,
    DateTime? SubmittedAt,
    DateTime? AcknowledgedAt,
    DateTime? WithdrawnAt,
    string? WithdrawReason,
    bool CanAcknowledge,
    IReadOnlyList<ConsoleClaimAnswerDto> CollegeAnswers,
    IReadOnlyList<ConsoleClaimAnswerDto> ProfileAnswers,
    IReadOnlyList<ConsoleClaimAcknowledgmentDto> Acknowledgments,
    IReadOnlyList<ConsoleClaimEventDto> Events,
    IReadOnlyList<ConsoleClaimDeliveryDto> Deliveries,
    IReadOnlyList<string> Programs);

/// <summary>A Program Administrator withdraws a claim for the student: a WithdrawReason lookup code and the audit reason (10 to 500 characters).</summary>
public sealed record WithdrawOnBehalfRequest(string ReasonCode, string Reason);
