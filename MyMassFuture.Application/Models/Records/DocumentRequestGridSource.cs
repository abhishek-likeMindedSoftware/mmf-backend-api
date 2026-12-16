using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Models.Records;

/// <summary>The flat query row of the Document requests grid; every column is one SQL expression.</summary>
public sealed class DocumentRequestGridSource
{
    /// <summary>What <see cref="RequestedBy"/> says when DHE asked.</summary>
    public const string DheLabel = "DHE";

    public Guid Id { get; init; }
    public Guid StudentId { get; init; }
    public string StudentFirstName { get; init; } = string.Empty;
    public string StudentLastName { get; init; } = string.Empty;
    public string? StudentPreferredName { get; init; }
    public string Sasid { get; init; } = string.Empty;
    public string SasidLast4 { get; init; } = string.Empty;

    /// <summary>The college that asked; null when DHE asked.</summary>
    public Guid? InstitutionId { get; init; }

    /// <summary>The college's short name, or <see cref="DheLabel"/>.</summary>
    public string RequestedBy { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;
    public string? Instructions { get; init; }
    public DocumentRequestStatus Status { get; init; }
    public DateOnly? DueDate { get; init; }
    public DateTime? RequestedAt { get; init; }
    public string? ReturnReason { get; init; }
    public string? ReviewedBy { get; init; }
    public DateTime? ReviewedAt { get; init; }

    /// <summary>Uploads the student has not removed.</summary>
    public int UploadCount { get; init; }

    /// <summary>The newest upload's file name, or null.</summary>
    public string? LatestFileName { get; init; }
}
