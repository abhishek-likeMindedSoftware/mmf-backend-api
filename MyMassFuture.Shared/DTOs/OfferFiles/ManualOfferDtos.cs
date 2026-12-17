using System.ComponentModel.DataAnnotations;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.OfferFiles;

/// <summary>The limits of the Add offer fields: the same checks the offer file rows get.</summary>
public static class ManualOfferLimits
{
    /// <summary>The largest amount of one cost or aid line, in whole dollars.</summary>
    public const int MaxAmount = 1_000_000;
    public const int MaxNote = 500;
    public const int MaxGrantName = 100;
}

/// <summary>
/// <c>POST /api/console/offers</c> (Program Administrator): one offer typed in by hand, with the cost lines and aid an offer
/// file row would carry. It joins the term's published offer file. Money is whole US dollars, sample figures.
/// </summary>
public sealed class CreateOfferRequest
{
    [Required]
    public Guid? StudentId { get; set; }

    [Required, MaxLength(20)]
    public string InstitutionCode { get; set; } = string.Empty;

    /// <summary>A direct admission program of the college, or empty for an offer to the college.</summary>
    [MaxLength(30)]
    public string? ProgramCode { get; set; }

    [Required, MaxLength(10)]
    public string TermCode { get; set; } = string.Empty;

    [Required]
    public OfferType? OfferType { get; set; }

    /// <summary>Required for AdditionalStepRequired; ignored for DirectAdmission.</summary>
    [MaxLength(ManualOfferLimits.MaxNote)]
    public string? AdditionalStepNote { get; set; }

    [Required, Range(0, ManualOfferLimits.MaxAmount)]
    public int? Tuition { get; set; }

    [Required, Range(0, ManualOfferLimits.MaxAmount)]
    public int? MandatoryFees { get; set; }

    /// <summary>Empty when the college has no housing.</summary>
    [Range(0, ManualOfferLimits.MaxAmount)]
    public int? Housing { get; set; }

    [Range(0, ManualOfferLimits.MaxAmount)]
    public int? Meals { get; set; }

    [Range(0, ManualOfferLimits.MaxAmount)]
    public int BooksAndSupplies { get; set; }

    [Range(0, ManualOfferLimits.MaxAmount)]
    public int Transportation { get; set; }

    [Range(0, ManualOfferLimits.MaxAmount)]
    public int Personal { get; set; }

    [Range(0, ManualOfferLimits.MaxAmount)]
    public int Pell { get; set; }

    [Range(0, ManualOfferLimits.MaxAmount)]
    public int MassGrantPlus { get; set; }

    [Range(0, ManualOfferLimits.MaxAmount)]
    public int InstitutionalGrant { get; set; }

    /// <summary>Required when <see cref="OtherGrantAmount"/> is more than 0.</summary>
    [MaxLength(ManualOfferLimits.MaxGrantName)]
    public string? OtherGrantName { get; set; }

    [Range(0, ManualOfferLimits.MaxAmount)]
    public int OtherGrantAmount { get; set; }

    [Required]
    public string Reason { get; set; } = string.Empty;
}
