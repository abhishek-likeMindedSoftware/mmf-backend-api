using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.OfferFiles;

/// <summary>
/// One column of the offer file layout: the field it fills (the target a field mapping names), its default transform, and
/// whether every row must have it (03-business-rules.md section 5 step 2).
/// </summary>
public sealed record OfferFileField(string Column, string TargetEntity, string TargetField, FieldTransform DefaultTransform, bool AlwaysRequired);

/// <summary>
/// The offer file layout v1 (03-business-rules.md section 5): its columns, in file order, and the upload limits. Rows are
/// stored and validated by these column names; an uploaded file's own headings reach them through the offer file source's
/// field mappings (<see cref="OfferFileMapping"/>).
/// </summary>
public static class OfferFileLayout
{
    public const string Sasid = "sasid";
    public const string InstitutionCode = "institution_code";
    public const string ProgramCode = "program_code";
    public const string TermCode = "term_code";
    public const string OfferType = "offer_type";
    public const string AdditionalStepNote = "additional_step_note";
    public const string Tuition = "tuition";
    public const string MandatoryFees = "mandatory_fees";
    public const string Housing = "housing";
    public const string Meals = "meals";
    public const string BooksSupplies = "books_supplies";
    public const string Transportation = "transportation";
    public const string Personal = "personal";
    public const string Pell = "pell";
    public const string MassGrantPlus = "massgrant_plus";
    public const string InstitutionalGrant = "institutional_grant";
    public const string OtherGrantName = "other_grant_name";
    public const string OtherGrantAmount = "other_grant_amount";

    /// <summary>The largest upload: 20 MB.</summary>
    public const long MaxBytes = 20L * 1024 * 1024;

    public const string Extension = ".csv";

    /// <summary>Where the originals are kept in <c>IFileStorage</c>.</summary>
    public const string StorageFolder = "offer-files";

    /// <summary>Every column, in the order the file and the Fix form show them.</summary>
    public static readonly IReadOnlyList<string> Columns =
    [
        Sasid, InstitutionCode, ProgramCode, TermCode, OfferType, AdditionalStepNote, Tuition, MandatoryFees, Housing, Meals,
        BooksSupplies, Transportation, Personal, Pell, MassGrantPlus, InstitutionalGrant, OtherGrantName, OtherGrantAmount,
    ];

    /// <summary>The money columns, each a whole number of dollars when given.</summary>
    public static readonly IReadOnlyList<string> MoneyColumns =
    [
        Tuition, MandatoryFees, Housing, Meals, BooksSupplies, Transportation, Personal, Pell, MassGrantPlus, InstitutionalGrant,
        OtherGrantAmount,
    ];

    /// <summary>
    /// What each column fills, in file order. A field mapping of the offer file source targets one of these (entity and field);
    /// the aid columns fill an <see cref="AidItem"/> of their aid type.
    /// </summary>
    public static readonly IReadOnlyList<OfferFileField> Fields =
    [
        new(Sasid, nameof(Offer), nameof(Offer.StudentId), FieldTransform.None, true),
        new(InstitutionCode, nameof(Offer), nameof(Offer.InstitutionId), FieldTransform.None, true),
        new(ProgramCode, nameof(Offer), nameof(Offer.ProgramId), FieldTransform.None, false),
        new(TermCode, nameof(Offer), nameof(Offer.TermId), FieldTransform.None, true),
        new(OfferType, nameof(Offer), nameof(Offer.OfferType), FieldTransform.None, true),
        new(AdditionalStepNote, nameof(Offer), nameof(Offer.AdditionalStepNote), FieldTransform.Trim, false),
        new(Tuition, nameof(OfferCost), nameof(OfferCost.Tuition), FieldTransform.None, true),
        new(MandatoryFees, nameof(OfferCost), nameof(OfferCost.MandatoryFees), FieldTransform.None, true),
        new(Housing, nameof(OfferCost), nameof(OfferCost.Housing), FieldTransform.None, false),
        new(Meals, nameof(OfferCost), nameof(OfferCost.Meals), FieldTransform.None, false),
        new(BooksSupplies, nameof(OfferCost), nameof(OfferCost.BooksAndSupplies), FieldTransform.None, false),
        new(Transportation, nameof(OfferCost), nameof(OfferCost.Transportation), FieldTransform.None, false),
        new(Personal, nameof(OfferCost), nameof(OfferCost.Personal), FieldTransform.None, false),
        new(Pell, nameof(AidItem), nameof(AidType.FederalPell), FieldTransform.None, false),
        new(MassGrantPlus, nameof(AidItem), nameof(AidType.MassGrantPlus), FieldTransform.None, false),
        new(InstitutionalGrant, nameof(AidItem), nameof(AidType.Institutional), FieldTransform.None, false),
        new(OtherGrantName, nameof(AidItem), nameof(AidItem.Name), FieldTransform.Trim, false),
        new(OtherGrantAmount, nameof(AidItem), nameof(AidItem.Amount), FieldTransform.None, false),
    ];

    private static readonly HashSet<string> ColumnSet = new(Columns, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The row with every layout column (missing ones empty), trimmed, keyed by the column's own name. Unknown keys are dropped.
    /// </summary>
    public static Dictionary<string, string> Normalize(IReadOnlyDictionary<string, string>? values)
    {
        var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (values is not null)
        {
            foreach (var (key, value) in values)
            {
                if (ColumnSet.Contains(key))
                {
                    byName[key] = value?.Trim() ?? string.Empty;
                }
            }
        }

        return Columns.ToDictionary(c => c, c => byName.TryGetValue(c, out var value) ? value : string.Empty, StringComparer.Ordinal);
    }
}
