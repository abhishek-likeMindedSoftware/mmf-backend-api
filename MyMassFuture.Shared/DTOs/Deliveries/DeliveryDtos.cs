using System.Text.Json;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Deliveries;

/// <summary>The student on a delivery row: institution users get only these two fields (03-business-rules.md section 10).</summary>
public sealed record DeliveryStudentDto(Guid StudentId, string DisplayName);

/// <summary>A row of the console Deliveries grid (<c>GET /api/console/deliveries</c>, DHE_CONSOLE_PLAN.md section 8.2).</summary>
public class DeliveryRowDto
{
    public Guid Id { get; init; }
    public string ClaimNumber { get; init; } = string.Empty;

    /// <summary><c>claim</c> or <c>withdraw</c>, as in the payload.</summary>
    public string Action { get; init; } = string.Empty;

    public DeliveryStudentDto Student { get; init; } = null!;
    public InstitutionRef Institution { get; init; } = null!;
    public ChannelType ChannelType { get; init; }
    public DeliveryStatus Status { get; init; }
    public int AttemptCount { get; init; }
    public DateTime? LastAttemptAt { get; init; }
    public string? LastError { get; init; }
    public string? ProgramName { get; init; }
    public HousingInterest? HousingInterest { get; init; }
    public DateTime? AcknowledgedAt { get; init; }

    /// <summary>The display name of the college user who acknowledged it.</summary>
    public string? AcknowledgedBy { get; init; }

    public DateTime CreatedAt { get; init; }
}

/// <summary>One send attempt (the detail page's Attempts tab).</summary>
public sealed record DeliveryAttemptDto(
    int AttemptNumber, DateTime AttemptedAt, bool Succeeded, int? HttpStatus, string? Error, int DurationMs, string TriggeredBy, string? ResendReason);

/// <summary>A delivery with its payload, attempts, history and actions (Resend for staff, Acknowledge for the college).</summary>
public sealed class DeliveryDetailDto : DeliveryRowDto
{
    public string PayloadVersion { get; init; } = string.Empty;

    /// <summary>The enrollment intent record exactly as sent (03-business-rules.md section 6).</summary>
    public JsonElement Payload { get; init; }

    public IReadOnlyList<DeliveryAttemptDto> Attempts { get; init; } = [];
    public IReadOnlyList<AuditEntryDto> History { get; init; } = [];
    public IReadOnlyList<ActionStateDto> Actions { get; init; } = [];
}

/// <summary>The deliveries a college user confirms it received (1 to 200).</summary>
public sealed record AcknowledgeDeliveriesRequest(IReadOnlyList<Guid>? Ids);

/// <summary>A delivery the acknowledge request left alone, and why.</summary>
public sealed record AcknowledgeSkippedDto(Guid Id, string ClaimNumber, string Reason);

public sealed record AcknowledgeResultDto(int Acknowledged, IReadOnlyList<AcknowledgeSkippedDto> Skipped);
