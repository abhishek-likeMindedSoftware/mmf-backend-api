using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Students;

/// <summary>
/// A student's request to correct a school record field (DHE_CONSOLE_PLAN.md section 8.2, <c>CorrectionDto</c>): the Profile
/// corrections grid, the Student 360 Corrections tab and the result of approve and reject.
/// </summary>
public sealed class CorrectionDto
{
    public Guid Id { get; init; }
    public StudentRef Student { get; init; } = new(Guid.Empty, string.Empty, string.Empty, string.Empty, string.Empty);

    /// <summary>The field as stored, such as <c>LastName</c>.</summary>
    public string FieldName { get; init; } = string.Empty;

    /// <summary>The field as staff read it, such as "Legal last name".</summary>
    public string FieldLabel { get; init; } = string.Empty;

    /// <summary>The value on the record when the student asked.</summary>
    public string CurrentValue { get; init; } = string.Empty;
    public string RequestedValue { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;

    /// <summary>The document the student attached, or null.</summary>
    public CorrectionDocumentDto? SupportingDocument { get; init; }
    public ChangeRequestStatus Status { get; init; }
    public DateTime SubmittedAt { get; init; }

    /// <summary>The reviewer's display name, or the stored username when the account is gone.</summary>
    public string? ReviewedBy { get; init; }
    public DateTime? ReviewedAt { get; init; }
    public string? ResolutionNote { get; init; }

    /// <summary>The work item opened with the request, such as <c>WQ-1061</c>.</summary>
    public string? WorkItemNumber { get; init; }
    public Guid? WorkItemId { get; init; }

    /// <summary>Approve and Reject, with the reason when the caller cannot use them now.</summary>
    public IReadOnlyList<ActionStateDto> Actions { get; init; } = [];
}

/// <summary>The file a student attached to a correction request.</summary>
public sealed record CorrectionDocumentDto(Guid Id, string FileName);

/// <summary>Approve or reject a correction with a note of 10 to 500 characters, kept on the request and in the audit log.</summary>
public sealed record ResolveCorrectionRequest(string ResolutionNote);
