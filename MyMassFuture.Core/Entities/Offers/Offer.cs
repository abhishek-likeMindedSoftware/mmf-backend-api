using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>A college's offer to a student for a term, created from an offer file.</summary>
public class Offer : BaseEntity
{
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public Guid InstitutionId { get; set; }
    public Institution Institution { get; set; } = null!;

    /// <summary>Null when the offer is to the institution, not one program.</summary>
    public Guid? ProgramId { get; set; }
    public Program? Program { get; set; }

    public Guid TermId { get; set; }
    public Term Term { get; set; } = null!;

    public OfferType OfferType { get; set; }
    public OfferStatus Status { get; set; } = OfferStatus.Available;

    /// <summary>Required when <see cref="OfferType"/> is AdditionalStepRequired.</summary>
    public string? AdditionalStepNote { get; set; }

    /// <summary>The file version that created it.</summary>
    public Guid OfferFileId { get; set; }
    public OfferFile OfferFile { get; set; } = null!;

    public Guid? OfferFileRecordId { get; set; }
    public OfferFileRecord? OfferFileRecord { get; set; }

    public DateTime IssuedAt { get; set; }

    public OfferCost? Cost { get; set; }
    public ICollection<AidItem> AidItems { get; set; } = [];
}
