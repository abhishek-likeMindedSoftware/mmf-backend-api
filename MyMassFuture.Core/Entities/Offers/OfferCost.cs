namespace MyMassFuture.Core.Entities;

/// <summary>An offer's yearly cost in whole dollars (one per offer).</summary>
public class OfferCost : BaseEntity
{
    public Guid OfferId { get; set; }
    public Offer Offer { get; set; } = null!;

    public int Tuition { get; set; }
    public int MandatoryFees { get; set; }

    /// <summary>Null when the institution has no housing.</summary>
    public int? Housing { get; set; }

    public int? Meals { get; set; }
    public int BooksAndSupplies { get; set; }
    public int Transportation { get; set; }
    public int Personal { get; set; }

    /// <summary>Sum of the cost lines, computed on save.</summary>
    public int TotalCost { get; set; }

    /// <summary>Sum of the offer's AidItems where IsGrant.</summary>
    public int TotalGrants { get; set; }

    /// <summary>TotalCost minus TotalGrants.</summary>
    public int EstimatedNetCost { get; set; }

    /// <summary>Always true in the demo.</summary>
    public bool IsSampleFigure { get; set; } = true;
}
