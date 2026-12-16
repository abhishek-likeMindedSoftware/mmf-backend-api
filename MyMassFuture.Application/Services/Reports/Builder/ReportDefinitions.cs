using System.Text.Json;
using MyMassFuture.Shared.DTOs.Reports;

namespace MyMassFuture.Application.Services.Reports.Builder;

/// <summary>A report builder query as stored in <c>SavedReport.DefinitionJson</c> (camelCase JSON) and tidied before use.</summary>
public static class ReportDefinitions
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string ToJson(ReportBuilderQuery query) => JsonSerializer.Serialize(Normalize(query), Options);

    /// <summary>The stored definition; an empty one when the JSON does not read as a query.</summary>
    public static ReportBuilderQuery FromJson(string json)
    {
        try
        {
            return Normalize(JsonSerializer.Deserialize<ReportBuilderQuery>(json, Options) ?? new ReportBuilderQuery());
        }
        catch (JsonException)
        {
            return new ReportBuilderQuery();
        }
    }

    /// <summary>A copy with no null lists or entries, every name trimmed, the aggregate in lower case and the chart type set.</summary>
    public static ReportBuilderQuery Normalize(ReportBuilderQuery? query)
    {
        query ??= new ReportBuilderQuery();
        return new ReportBuilderQuery
        {
            Dataset = query.Dataset?.Trim() ?? string.Empty,
            Rows = (query.Rows ?? []).Select(r => r?.Trim() ?? string.Empty).ToList(),
            Columns = (query.Columns ?? []).Select(c => c?.Trim() ?? string.Empty).ToList(),
            Values = (query.Values ?? []).Where(v => v is not null).Select(v => new ReportValueDef
            {
                Field = string.IsNullOrWhiteSpace(v.Field) ? null : v.Field.Trim(),
                Aggregate = v.Aggregate?.Trim().ToLowerInvariant() ?? string.Empty,
            }).ToList(),
            Filters = (query.Filters ?? []).Where(f => f is not null).Select(f => new ReportFilterRule
            {
                Field = f.Field?.Trim() ?? string.Empty,
                Op = f.Op?.Trim().ToLowerInvariant() ?? string.Empty,
                Values = (f.Values ?? []).Select(v => v?.Trim() ?? string.Empty).ToList(),
            }).ToList(),
            ChartType = string.IsNullOrWhiteSpace(query.ChartType) ? ReportChartTypes.None : query.ChartType.Trim(),
        };
    }
}
