namespace MyMassFuture.Core.Entities;

/// <summary>A student's saved flag, private note and views for one offer. Unique on (Offer, Student).</summary>
public class OfferStudentAction : BaseEntity
{
    public Guid OfferId { get; set; }
    public Offer Offer { get; set; } = null!;

    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public bool IsSaved { get; set; }

    /// <summary>Only the student sees it.</summary>
    public string? PrivateNote { get; set; }

    public DateTime? FirstViewedAt { get; set; }
    public DateTime? LastViewedAt { get; set; }
}
