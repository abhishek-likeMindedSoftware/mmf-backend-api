using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>One line of aid on an offer, in whole dollars.</summary>
public class AidItem : BaseEntity
{
    public Guid OfferId { get; set; }
    public Offer Offer { get; set; } = null!;

    public AidType AidType { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Amount { get; set; }

    /// <summary>True for grants and scholarships.</summary>
    public bool IsGrant { get; set; }

    public bool IsEstimate { get; set; } = true;
}
