using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Offers;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.OfferFiles;

/// <summary>A row of the Offer files grid (DHE_CONSOLE_PLAN.md section 8.2, <c>OfferFileRowDto</c>).</summary>
public class OfferFileRowDto
{
    public Guid Id { get; init; }
    public string FileName { get; init; } = string.Empty;
    public int Version { get; init; }
    public TermRef Term { get; init; } = new(string.Empty, string.Empty);
    public OfferFileStatus Status { get; init; }
    public bool IsCurrent { get; init; }
    public int TotalRows { get; init; }

    /// <summary>Rows that are Valid, Fixed or Loaded.</summary>
    public int ValidRows { get; init; }
    public int ErrorRows { get; init; }
    public int DuplicateRows { get; init; }

    /// <summary>The display name of the person who uploaded it.</summary>
    public string UploadedBy { get; init; } = string.Empty;
    public DateTime ReceivedAt { get; init; }
    public DateTime? ValidatedAt { get; init; }
    public DateTime? PublishedAt { get; init; }
}

/// <summary><c>GET /api/console/offer-files/{id}</c>: the file with its timeline, what publishing did and the actions.</summary>
public sealed class OfferFileDetailDto : OfferFileRowDto
{
    public IReadOnlyList<OfferFileTimelineStepDto> Timeline { get; init; } = [];
    public int OffersCreated { get; init; }
    public int OffersUpdated { get; init; }
    public int OffersSuperseded { get; init; }

    /// <summary>Validate, Reprocess and Publish.</summary>
    public IReadOnlyList<ActionStateDto> Actions { get; init; } = [];
}

/// <summary>One step of the Received, Validated, Published timeline; <c>At</c> is null until it happens.</summary>
public sealed record OfferFileTimelineStepDto(string Step, DateTime? At, string? By);

/// <summary>One row of an offer file with its validation result (DHE_CONSOLE_PLAN.md section 8.2).</summary>
public sealed class OfferFileRecordDto
{
    public Guid Id { get; init; }
    public int RowNumber { get; init; }
    public RecordStatus Status { get; init; }
    public string? Sasid { get; init; }

    /// <summary>"Last, First" of the matched student; null when the SASID matched no one.</summary>
    public string? StudentName { get; init; }
    public string? InstitutionCode { get; init; }
    public string? ProgramCode { get; init; }
    public string? OfferType { get; init; }
    public IReadOnlyList<string> ErrorMessages { get; init; } = [];

    /// <summary>The row as received (or as fixed), keyed by the offer file columns (03-business-rules.md section 5).</summary>
    public IReadOnlyDictionary<string, string> RawData { get; init; } = new Dictionary<string, string>();
    public Guid? OfferId { get; init; }
}

/// <summary>The corrected values of a row; every offer file column may be sent. Revalidated on save.</summary>
public sealed record FixRecordRequest(IReadOnlyDictionary<string, string> RawData);

/// <summary>What publishing the file would do, for the confirmation dialog.</summary>
public sealed record PublishPreviewDto(
    int ToCreate,
    int ToUpdate,
    int ToSupersede,
    int ClaimedUnchanged,
    int ErrorRowsRemaining,
    int? SupersedesVersion);

/// <summary>An offer in console lists (DHE_CONSOLE_PLAN.md section 8.2, <c>ConsoleOfferRowDto</c>).</summary>
public class ConsoleOfferRowDto
{
    public Guid Id { get; init; }
    public StudentRef Student { get; init; } = new(Guid.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
    public InstitutionRef Institution { get; init; } = new(string.Empty, string.Empty, string.Empty, default);
    public string? ProgramName { get; init; }
    public TermRef Term { get; init; } = new(string.Empty, string.Empty);
    public OfferType OfferType { get; init; }
    public OfferStatus Status { get; init; }

    /// <summary>Whole dollars, a sample figure.</summary>
    public int EstimatedNetCost { get; init; }
    public int FileVersion { get; init; }
    public DateTime IssuedAt { get; init; }
}

/// <summary><c>GET /api/console/offers/{id}</c>: the offer with its cost lines, aid, the claim on it and Withdraw.</summary>
public sealed class ConsoleOfferDetailDto : ConsoleOfferRowDto
{
    /// <summary>The offer file version that loaded it, for the link to the file.</summary>
    public Guid OfferFileId { get; init; }
    public string? AdditionalStepNote { get; init; }

    /// <summary>Whole dollars, sample figures.</summary>
    public OfferCostDto Costs { get; init; } = new(0, 0, null, null, 0, 0, 0, 0, 0, 0, true);
    public IReadOnlyList<AidItemDto> Aid { get; init; } = [];

    /// <summary>The claim on this offer that is not withdrawn, or null.</summary>
    public string? ClaimNumber { get; init; }

    /// <summary>Withdraw, with the reason when the caller cannot use it now.</summary>
    public IReadOnlyList<ActionStateDto> Actions { get; init; } = [];
}
