using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Models.Students;

/// <summary>The flat query row of the Profile corrections grid; every column is one SQL expression.</summary>
public sealed class CorrectionGridSource
{
    public Guid Id { get; init; }
    public Guid StudentId { get; init; }
    public string StudentFirstName { get; init; } = string.Empty;
    public string StudentLastName { get; init; } = string.Empty;
    public string? StudentPreferredName { get; init; }
    public string Sasid { get; init; } = string.Empty;
    public string SasidLast4 { get; init; } = string.Empty;
    public string FieldName { get; init; } = string.Empty;
    public string CurrentValue { get; init; } = string.Empty;
    public string RequestedValue { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public Guid? SupportingDocumentId { get; init; }
    public string? SupportingDocumentName { get; init; }

    /// <summary>True when a document is attached (the grid's Document column filter).</summary>
    public bool HasDocument { get; init; }
    public ChangeRequestStatus Status { get; init; }
    public DateTime SubmittedAt { get; init; }

    /// <summary>The reviewer's display name, or the stored username when the account is gone.</summary>
    public string? ReviewedBy { get; init; }
    public DateTime? ReviewedAt { get; init; }
    public string? ResolutionNote { get; init; }
    public Guid? WorkItemId { get; init; }
    public string? WorkItemNumber { get; init; }
}
