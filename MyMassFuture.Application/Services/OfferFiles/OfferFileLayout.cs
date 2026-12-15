namespace MyMassFuture.Application.Services.OfferFiles;

/// <summary>The offer file layout v1 (03-business-rules.md section 5): its columns, in file order, and the upload limits.</summary>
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

    private static readonly HashSet<string> ColumnSet = new(Columns, StringComparer.OrdinalIgnoreCase);

    /// <summary>True when the header names every column exactly once (any order, any case) and nothing else.</summary>
    public static bool HeaderMatches(IReadOnlyList<string> header)
    {
        ArgumentNullException.ThrowIfNull(header);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return header.Count == Columns.Count && header.All(h => ColumnSet.Contains(h) && seen.Add(h));
    }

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
