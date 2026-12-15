using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>A version of the yearly offer file for a term. One current file per term.</summary>
public class OfferFile : BaseEntity
{
    public string FileName { get; set; } = string.Empty;

    public Guid TermId { get; set; }
    public Term Term { get; set; } = null!;

    /// <summary>1, 2, 3 per term. Unique with the term.</summary>
    public int Version { get; set; }

    public OfferFileStatus Status { get; set; } = OfferFileStatus.Received;
    public bool IsCurrent { get; set; }
    public int TotalRows { get; set; }
    public int ValidRows { get; set; }
    public int ErrorRows { get; set; }
    public int DuplicateRows { get; set; }

    /// <summary>The original file in <c>IFileStorage</c>.</summary>
    public string StorageKey { get; set; } = string.Empty;

    public string UploadedByUserName { get; set; } = string.Empty;
    public DateTime? ReceivedAt { get; set; }
    public DateTime? ValidatedAt { get; set; }
    public DateTime? PublishedAt { get; set; }

    /// <summary>Offers this file created when it was published.</summary>
    public int OffersCreated { get; set; }

    /// <summary>Available offers this file replaced the figures of when it was published.</summary>
    public int OffersUpdated { get; set; }

    /// <summary>Available offers that were missing from this file and were superseded when it was published.</summary>
    public int OffersSuperseded { get; set; }

    public ICollection<OfferFileRecord> Records { get; set; } = [];
}
