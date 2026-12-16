using System.Globalization;
using MyMassFuture.Shared.DTOs.DataSources;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.OfferFiles;

/// <summary>One mapped heading of an uploaded offer file: the layout column it fills, how its value is cleaned, and if it is required.</summary>
public sealed record OfferFileMappedColumn(string SourceField, string Column, FieldTransform Transform, bool IsRequired);

/// <summary>
/// How an uploaded offer file's headings become the layout columns (03-business-rules.md section 5 step 2): the saved field
/// mappings of the offer file data source, or the layout itself when that source has none. The upload reads the file
/// through it (header check, then one value per mapped heading with its transform), and validation adds its required
/// columns to the layout's own required ones. Rows are stored by layout column, so Fix and Reprocess need no mapping.
/// </summary>
public sealed class OfferFileMapping
{
    private const string DateFormat = "yyyy-MM-dd";

    private static readonly string[] DateFormats = ["yyyy-MM-dd", "M/d/yyyy", "MM/dd/yyyy", "M-d-yyyy", "yyyyMMdd"];

    private static readonly IReadOnlyDictionary<(string Entity, string Field), OfferFileField> ByTarget =
        OfferFileLayout.Fields.ToDictionary(f => (f.TargetEntity, f.TargetField));

    private readonly IReadOnlyList<OfferFileMappedColumn> _columns;

    public OfferFileMapping(IReadOnlyList<OfferFileMappedColumn> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        _columns = columns;
        RequiredColumns = columns.Where(c => c.IsRequired).Select(c => c.Column).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The layout as it is: each heading is the column name, with the layout's default transforms and required columns.</summary>
    public static OfferFileMapping Default { get; } = new(
        OfferFileLayout.Fields.Select(f => new OfferFileMappedColumn(f.Column, f.Column, f.DefaultTransform, f.AlwaysRequired)).ToList());

    /// <summary>The headings an upload must have, in the mapping's order.</summary>
    public IReadOnlyList<string> SourceFields => _columns.Select(c => c.SourceField).ToList();

    /// <summary>The layout columns that must have a value, as the mappings mark them (the layout's own required columns are always checked).</summary>
    public IReadOnlySet<string> RequiredColumns { get; }

    /// <summary>
    /// The saved mappings of the offer file source as a mapping, in their order. Mappings to a target outside the layout are
    /// left out (saving refuses them). No mappings at all means the layout itself.
    /// </summary>
    public static OfferFileMapping FromSaved(IReadOnlyList<FieldMappingDto> mappings)
    {
        ArgumentNullException.ThrowIfNull(mappings);
        var columns = mappings
            .OrderBy(m => m.SortOrder)
            .Select(m => ByTarget.TryGetValue((m.TargetEntity, m.TargetField), out var field)
                ? new OfferFileMappedColumn(m.SourceField, field.Column, m.Transform, m.IsRequired)
                : null)
            .OfType<OfferFileMappedColumn>()
            .ToList();
        return columns.Count == 0 ? Default : new OfferFileMapping(columns);
    }

    /// <summary>True when the header names every mapped heading exactly once (any order, any case) and nothing else.</summary>
    public bool HeaderMatches(IReadOnlyList<string> header)
    {
        ArgumentNullException.ThrowIfNull(header);
        var expected = _columns.Select(c => c.SourceField).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return header.Count == expected.Count && header.All(h => expected.Contains(h) && seen.Add(h));
    }

    /// <summary>One file row (keyed by heading, any case) as layout columns, each value cleaned by its transform.</summary>
    public Dictionary<string, string> ToLayout(IReadOnlyDictionary<string, string> row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var byHeading = new Dictionary<string, string>(row, StringComparer.OrdinalIgnoreCase);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var column in _columns)
        {
            values[column.Column] = Apply(column.Transform, byHeading.TryGetValue(column.SourceField, out var value) ? value : string.Empty);
        }

        return values;
    }

    /// <summary>
    /// A value after its transform. Every value is trimmed first. ParseDate writes yyyy-MM-dd and leaves a value it cannot read
    /// as it is, so validation reports it; LookupCode compares codes in upper case.
    /// </summary>
    public static string Apply(FieldTransform transform, string? value)
    {
        var text = (value ?? string.Empty).Trim();
        return transform switch
        {
            FieldTransform.Upper or FieldTransform.LookupCode => text.ToUpperInvariant(),
            FieldTransform.Digits => new string(text.Where(char.IsAsciiDigit).ToArray()),
            FieldTransform.ParseDate => DateOnly.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? date.ToString(DateFormat, CultureInfo.InvariantCulture)
                : text,
            _ => text,
        };
    }

    /// <summary>
    /// The extra rules for the offer file source's mappings, checked on save in the request's order: each target is a layout
    /// field, used once, and the layout's required fields are all mapped. Errors are keyed <c>mappings[i].targetField</c>,
    /// or <c>mappings</c> for a missing field.
    /// </summary>
    public static Dictionary<string, string[]> CheckSaved(IReadOnlyList<FieldMappingDto> mappings)
    {
        ArgumentNullException.ThrowIfNull(mappings);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < mappings.Count; i++)
        {
            var key = string.Create(CultureInfo.InvariantCulture, $"mappings[{i}].targetField");
            if (!ByTarget.TryGetValue((mappings[i].TargetEntity, mappings[i].TargetField), out var field))
            {
                errors[key] = ["Map to an offer file field, such as Offer StudentId or OfferCost Tuition."];
            }
            else if (!used.Add(field.Column))
            {
                errors[key] = ["Another mapping already fills this field."];
            }
        }

        var missing = OfferFileLayout.Fields.Where(f => f.AlwaysRequired && !used.Contains(f.Column)).ToList();
        if (missing.Count > 0 && errors.Count == 0)
        {
            errors["mappings"] =
                [$"Map every required offer file field: {string.Join(", ", missing.Select(f => $"{f.TargetEntity} {f.TargetField}"))}."];
        }

        return errors;
    }
}
