using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Models.Deliveries;

/// <summary>The flat query row of the console Deliveries grid: every column as one SQL expression.</summary>
public sealed class DeliveryGridSource
{
    public Guid Id { get; init; }
    public Guid ClaimId { get; init; }
    public string ClaimNumber { get; init; } = string.Empty;
    public DeliveryAction Action { get; init; }

    /// <summary>The student withdrew the claim (a claim record is then not acknowledged).</summary>
    public bool ClaimWithdrawn { get; init; }

    public Guid StudentId { get; init; }
    public string StudentFirstName { get; init; } = string.Empty;
    public string StudentLastName { get; init; } = string.Empty;
    public string? StudentPreferredName { get; init; }

    /// <summary>"Last, First", the column the grid sorts and filters on.</summary>
    public string StudentName { get; init; } = string.Empty;

    public Guid InstitutionId { get; init; }
    public string InstitutionCode { get; init; } = string.Empty;
    public string InstitutionShortName { get; init; } = string.Empty;
    public string InstitutionSlug { get; init; } = string.Empty;
    public InstitutionSegment InstitutionSegment { get; init; }
    public ChannelType ChannelType { get; init; }
    public DeliveryStatus Status { get; init; }
    public int AttemptCount { get; init; }
    public DateTime? LastAttemptAt { get; init; }
    public string? LastError { get; init; }
    public string? ProgramName { get; init; }
    public HousingInterest? Housing { get; init; }
    public DateTime? AcknowledgedAt { get; init; }
    public string? AcknowledgedBy { get; init; }
    public DateTime CreatedAt { get; init; }
}

/// <summary>What the detail page adds to the grid row: the payload as sent and the attempts, oldest first.</summary>
public sealed record DeliveryDetailView(string PayloadVersion, string PayloadJson, IReadOnlyList<DeliveryAttemptView> Attempts);

public sealed record DeliveryAttemptView(
    Guid Id, int AttemptNumber, DateTime AttemptedAt, bool Succeeded, int? HttpStatus, string? Error, int DurationMs, string TriggeredBy, string? ResendReason);

/// <summary>The student columns an enrollment intent record carries (03-business-rules.md section 6).</summary>
public sealed record DeliveryStudentView(
    string Sasid,
    string FirstName,
    string LastName,
    string? PreferredName,
    DateOnly DateOfBirth,
    string? Email,
    string? MobilePhone,
    string AddressLine1,
    string? AddressLine2,
    string City,
    string State,
    string PostalCode,
    string HighSchoolCode,
    string HighSchoolName,
    int GraduationYear);

/// <summary>One send to a college, as the sender needs it. The secret travels by name only.</summary>
public sealed record DeliverySendRequest(
    Guid DeliveryId,
    int AttemptNumber,
    string InstitutionCode,
    ChannelType ChannelType,
    string? EndpointUrl,
    string? SecretName,
    string PayloadVersion,
    string PayloadJson);

/// <summary>How one send went. <see cref="Error"/> is short and never holds a secret or the payload.</summary>
public sealed record DeliverySendResult(bool Succeeded, int? HttpStatus, string? Error, int DurationMs);
