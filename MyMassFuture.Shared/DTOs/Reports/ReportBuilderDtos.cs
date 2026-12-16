using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Records;

namespace MyMassFuture.Shared.DTOs.Reports;

/// <summary>The report builder datasets (DHE_CONSOLE_PLAN.md section 8.2, <c>ReportDataset</c>).</summary>
public static class ReportDatasets
{
    public const string Students = "Students";
    public const string Offers = "Offers";
    public const string Claims = "Claims";
    public const string Deliveries = "Deliveries";
    public const string WorkItems = "WorkItems";
}

/// <summary>How a report builder value is computed over each group.</summary>
public static class ReportAggregates
{
    public const string Count = "count";
    public const string Sum = "sum";
    public const string Avg = "avg";
    public const string Min = "min";
    public const string Max = "max";
}

/// <summary>Report builder filter operators. <c>between</c> takes two values (from, to), <c>in</c> one or more, the others one.</summary>
public static class ReportFilterOps
{
    public const string Eq = "eq";
    public const string In = "in";
    public const string Gte = "gte";
    public const string Lte = "lte";
    public const string Between = "between";
}

public static class ReportChartTypes
{
    public const string Bar = "bar";
    public const string Line = "line";
    public const string StackedBar = "stackedBar";
    public const string None = "none";
}

/// <summary>The kinds of dataset field: text, number, money, date, enum (fixed values in <c>options</c>) and boolean.</summary>
public static class ReportFieldTypes
{
    public const string Text = "text";
    public const string Number = "number";
    public const string Money = "money";
    public const string Date = "date";
    public const string Enum = "enum";
    public const string Boolean = "boolean";
}

/// <summary>
/// One field of a dataset. <paramref name="Groupable"/> fields can be rows, columns and filters; <paramref name="Aggregatable"/>
/// fields can be summed, averaged and so on. <paramref name="Options"/> lists the values of an enum or boolean field.
/// </summary>
public sealed record DatasetFieldDto(string Key, string Label, string Type, bool Groupable, bool Aggregatable, IReadOnlyList<LookupItemDto>? Options);

/// <summary>A dataset the caller may build reports on.</summary>
public sealed record DatasetDto(string Dataset, string Label, IReadOnlyList<DatasetFieldDto> Fields);

/// <summary>One value of a report builder query: <c>count</c> needs no field; the other aggregates need an aggregatable field.</summary>
public sealed class ReportValueDef
{
    public string? Field { get; set; }

    public string Aggregate { get; set; } = ReportAggregates.Count;
}

/// <summary>One filter: <c>values</c> holds one value (eq, gte, lte), one or more (in) or two (between, from and to).</summary>
public sealed class ReportFilterRule
{
    public string Field { get; set; } = string.Empty;

    public string Op { get; set; } = ReportFilterOps.Eq;

    public List<string> Values { get; set; } = [];
}

/// <summary>
/// A report builder definition: group by the <c>rows</c> fields (and pivot the <c>columns</c> fields across), compute the
/// <c>values</c> for each group, over the rows that pass every filter.
/// </summary>
public sealed class ReportBuilderQuery
{
    public string Dataset { get; set; } = string.Empty;

    public List<string> Rows { get; set; } = [];

    public List<string> Columns { get; set; } = [];

    public List<ReportValueDef> Values { get; set; } = [];

    public List<ReportFilterRule> Filters { get; set; } = [];

    public string ChartType { get; set; } = ReportChartTypes.None;
}

/// <summary>A report builder run: the report, how many rows it has in all, and whether only the first 5,000 are listed.</summary>
public sealed record ReportBuilderResultDto(
    string Code,
    string Name,
    DateTime GeneratedAt,
    IReadOnlyList<ReportFilterDefDto> Filters,
    IReadOnlyDictionary<string, string> AppliedFilters,
    ChartSpecDto? Chart,
    IReadOnlyList<ReportColumnDto> Columns,
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows,
    IReadOnlyDictionary<string, decimal>? Totals,
    int RowCount,
    bool Truncated)
    : ReportResultDto(Code, Name, GeneratedAt, Filters, AppliedFilters, Chart, Columns, Rows, Totals);

/// <summary>A saved report builder definition. <paramref name="CanEdit"/> is true for its owner only.</summary>
public sealed record SavedReportDto(
    Guid Id,
    string Name,
    string Dataset,
    ReportBuilderQuery Definition,
    UserRef Owner,
    IReadOnlyList<string> SharedWithRoles,
    bool CanEdit,
    DateTime UpdatedAt);

/// <summary>Create or replace a saved report. <c>sharedWithRoles</c> are console role names; empty keeps it private.</summary>
public sealed class SaveReportRequest
{
    public string Name { get; set; } = string.Empty;

    public ReportBuilderQuery Definition { get; set; } = new();

    public List<string> SharedWithRoles { get; set; } = [];
}
