using MyMassFuture.Core.Auditing;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>One row of an offer file, with its validation result and the offer it created.</summary>
public class OfferFileRecord : BaseEntity
{
    public Guid OfferFileId { get; set; }
    public OfferFile OfferFile { get; set; } = null!;

    public int RowNumber { get; set; }

    /// <summary>JSON: the row as received, keyed by column name.</summary>
    [NotAudited]
    public string RawData { get; set; } = "{}";

    [AuditMask(AuditMaskKind.LastFour)]
    public string? Sasid { get; set; }

    public string? InstitutionCode { get; set; }
    public string? ProgramCode { get; set; }
    public string? OfferType { get; set; }
    public RecordStatus Status { get; set; }
    public string? ErrorMessages { get; set; }

    public Guid? StudentId { get; set; }
    public Student? Student { get; set; }

    public Guid? OfferId { get; set; }
    public Offer? Offer { get; set; }
}
