using MyMassFuture.Shared.DTOs.Records;

namespace MyMassFuture.Shared.DTOs.Reports;

/// <summary>The standard report codes (DHE_CONSOLE_PLAN.md section 8.2, <c>ReportCode</c>).</summary>
public static class ReportCodes
{
    public const string Participation = "participation";
    public const string OffersByInstitution = "offers-by-institution";
    public const string ClaimsActivity = "claims-activity";
    public const string InstitutionActivity = "institution-activity";
    public const string OfferFileStatus = "offer-file-status";
    public const string ExceptionsAging = "exceptions-aging";
}

/// <summary>The <c>format</c> values of a report: JSON for the page, CSV or Excel for a download.</summary>
public static class ReportFormats
{
    public const string Json = "json";
    public const string Csv = "csv";
    public const string Xlsx = "xlsx";

    /// <summary>True for <c>csv</c> and <c>xlsx</c> (the response is a file); anything else is answered as JSON or refused.</summary>
    public static bool IsFile(string? format) =>
        string.Equals(format?.Trim(), Csv, StringComparison.OrdinalIgnoreCase) || string.Equals(format?.Trim(), Xlsx, StringComparison.OrdinalIgnoreCase);
}

/// <summary>The kinds of report filter the Reports page draws.</summary>
public static class ReportFilterTypes
{
    public const string DateRange = "dateRange";
    public const string Select = "select";
}

/// <summary>How a report column is shown and exported.</summary>
public static class ReportColumnTypes
{
    public const string Text = "text";
    public const string Number = "number";
    public const string Percent = "percent";

    /// <summary>Whole US dollars (a sample figure).</summary>
    public const string Money = "money";
    /// <summary>An Eastern date, sent as yyyy-MM-dd.</summary>
    public const string Date = "date";

    /// <summary>A moment, sent as ISO 8601 UTC and shown in Eastern Time.</summary>
    public const string DateTime = "dateTime";
}

/// <summary>The query string of <c>GET /console/reports/{code}</c>. Every value is optional; the report says which it reads.</summary>
public sealed class ReportQuery
{
    /// <summary><c>json</c> (default), <c>csv</c> or <c>xlsx</c>.</summary>
    public string? Format { get; set; }

    /// <summary>A term code; the current term when empty.</summary>
    public string? Term { get; set; }

    /// <summary>The first Eastern date, yyyy-MM-dd.</summary>
    public string? From { get; set; }

    /// <summary>The last Eastern date, yyyy-MM-dd.</summary>
    public string? To { get; set; }

    /// <summary>A college code (DHE staff only; a college user always gets their own college).</summary>
    public string? Institution { get; set; }

    /// <summary>CommunityCollege, StateUniversity or UMass.</summary>
    public string? Segment { get; set; }

    /// <summary>A status the report filters on (offer file status).</summary>
    public string? Status { get; set; }
}

public sealed record ReportSummaryDto(string Code, string Name, string Description);

/// <summary>
/// <c>GET /console/reports</c>: the standard reports the caller may run, and the saved report builder reports they own or that are
/// shared with one of their roles (only those on a dataset the caller may use).
/// </summary>
public sealed record ReportListDto(IReadOnlyList<ReportSummaryDto> Standard, IReadOnlyList<SavedReportDto> Saved);

/// <summary>A filter the page shows: a date range (query keys <c>from</c> and <c>to</c>) or a select of <paramref name="Options"/>.</summary>
public sealed record ReportFilterDefDto(string Key, string Label, string Type, IReadOnlyList<LookupItemDto>? Options);

public sealed record ReportColumnDto(string Key, string Label, string Type);

public sealed record ChartSeriesDto(string Key, string Label);

/// <summary>How the page charts the rows: <c>line</c>, <c>bar</c> or <c>stackedBar</c> over <paramref name="XKey"/>.</summary>
public sealed record ChartSpecDto(string Type, string XKey, IReadOnlyList<ChartSeriesDto> Series);

/// <summary>
/// A report run: the filters it offers and the values it used, the columns, the rows (keyed by column key; dates as ISO 8601 UTC
/// or yyyy-MM-dd) and the totals of the number columns.
/// </summary>
public record ReportResultDto(
    string Code,
    string Name,
    DateTime GeneratedAt,
    IReadOnlyList<ReportFilterDefDto> Filters,
    IReadOnlyDictionary<string, string> AppliedFilters,
    ChartSpecDto? Chart,
    IReadOnlyList<ReportColumnDto> Columns,
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows,
    IReadOnlyDictionary<string, decimal>? Totals);
