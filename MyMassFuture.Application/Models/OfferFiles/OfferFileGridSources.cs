using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Models.OfferFiles;

/// <summary>The flat query row of the Offer files grid; every column is one SQL expression.</summary>
public sealed class OfferFileGridSource
{
    public Guid Id { get; init; }
    public string FileName { get; init; } = string.Empty;
    public int Version { get; init; }
    public Guid TermId { get; init; }
    public string TermCode { get; init; } = string.Empty;
    public string TermName { get; init; } = string.Empty;
    public OfferFileStatus Status { get; init; }
    public bool IsCurrent { get; init; }
    public int TotalRows { get; init; }
    public int ValidRows { get; init; }
    public int ErrorRows { get; init; }
    public int DuplicateRows { get; init; }

    /// <summary>The uploader's display name, or the username when the account is gone.</summary>
    public string UploadedBy { get; init; } = string.Empty;
    public DateTime ReceivedAt { get; init; }
    public DateTime? ValidatedAt { get; init; }
    public DateTime? PublishedAt { get; init; }
    public int OffersCreated { get; init; }
    public int OffersUpdated { get; init; }
    public int OffersSuperseded { get; init; }
}

/// <summary>The flat query row of an offer file's Rows and Errors grids.</summary>
public sealed class OfferFileRecordGridSource
{
    public Guid Id { get; init; }
    public Guid OfferFileId { get; init; }
    public int RowNumber { get; init; }
    public RecordStatus Status { get; init; }
    public string? Sasid { get; init; }
    public string? StudentName { get; init; }
    public string? InstitutionCode { get; init; }
    public string? ProgramCode { get; init; }
    public string? OfferType { get; init; }
    public string? ErrorMessages { get; init; }
    public string RawData { get; init; } = "{}";
    public Guid? OfferId { get; init; }
}

/// <summary>The flat query row of the console offer grids (an offer file's Offers tab now; the Offers page later).</summary>
public sealed class ConsoleOfferGridSource
{
    public Guid Id { get; init; }
    public Guid OfferFileId { get; init; }
    public Guid StudentId { get; init; }
    public string StudentFirstName { get; init; } = string.Empty;
    public string StudentLastName { get; init; } = string.Empty;
    public string? StudentPreferredName { get; init; }
    public string Sasid { get; init; } = string.Empty;
    public string SasidLast4 { get; init; } = string.Empty;
    public string InstitutionCode { get; init; } = string.Empty;
    public string InstitutionShortName { get; init; } = string.Empty;
    public string InstitutionSlug { get; init; } = string.Empty;
    public InstitutionSegment InstitutionSegment { get; init; }
    public string? ProgramName { get; init; }
    public string TermCode { get; init; } = string.Empty;
    public string TermName { get; init; } = string.Empty;
    public OfferType OfferType { get; init; }
    public OfferStatus Status { get; init; }
    public int EstimatedNetCost { get; init; }
    public int FileVersion { get; init; }
    public DateTime IssuedAt { get; init; }
}
