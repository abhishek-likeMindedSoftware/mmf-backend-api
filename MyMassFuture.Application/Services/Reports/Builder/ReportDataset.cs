using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Records;
using MyMassFuture.Shared.DTOs.Reports;

namespace MyMassFuture.Application.Services.Reports.Builder;

/// <summary>
/// A field a dataset offers to the report builder: a field of the dataset's grid, by its grid name. <paramref name="Group"/> fields
/// can be rows, columns and filters; <paramref name="Aggregate"/> fields (numbers) can be summed, averaged, and so on.
/// </summary>
internal sealed record ReportDatasetField(string Key, bool Group = true, bool Aggregate = false, string? Type = null);

/// <summary>The result of a report builder run, before it becomes a <see cref="ReportBuilderResultDto"/>.</summary>
internal sealed record ReportTable(
    IReadOnlyDictionary<string, string> Applied,
    ChartSpecDto? Chart,
    IReadOnlyList<ReportColumnDto> Columns,
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows,
    IReadOnlyDictionary<string, decimal>? Totals,
    int RowCount,
    bool Truncated);

/// <summary>A dataset the report builder runs on, behind one interface whatever its grid source type.</summary>
internal interface IReportDataset
{
    string Name { get; }

    string Label { get; }

    /// <summary>True when the caller may build reports on this dataset (the grid's own access rule).</summary>
    bool IsOpenTo(ICurrentUser user);

    DatasetDto Describe();

    /// <summary>Checks the query (field names, operators, limits); null when it is valid, otherwise the failure to return.</summary>
    ServiceResult? Check(ReportBuilderQuery query);

    /// <summary>Runs a query that passed <see cref="Check"/>, over the caller's scoped rows. Fails only on too many groups.</summary>
    Task<ServiceResult<ReportTable>> RunAsync(ReportBuilderQuery query, ICurrentUser user, IGridQueryExecutor executor, CancellationToken cancellationToken);
}

/// <summary>
/// The report builder engine over one grid (DHE_CONSOLE_PLAN.md section 8.3 "Report builder"). Filters reuse the grid's own filter
/// rules (<see cref="GridQueryBuilder"/>); grouping and aggregates run in SQL as one GROUP BY; pivoting the column fields across,
/// ordering and totals happen on the grouped rows in memory. Dates and times group by UTC day, as grid values do.
/// </summary>
internal sealed class ReportDataset<TSource, TRow> : IReportDataset
{
    /// <summary>Rows and columns together.</summary>
    public const int MaxGroupFields = 3;

    public const int MaxValues = 5;

    /// <summary>Groups read from the database; more is REPORT_TOO_MANY_GROUPS.</summary>
    public const int MaxGroups = 20_000;

    /// <summary>Pivot columns (column values times values); more is REPORT_TOO_MANY_GROUPS.</summary>
    public const int MaxPivotColumns = 40;

    /// <summary>Rows a result lists; the rest are counted in <c>rowCount</c> and flagged <c>truncated</c>.</summary>
    public const int MaxResultRows = 5_000;

    private const int AverageDecimals = 1;

    private const string KeyProperty = "Key";

    private static readonly Type[] KeyTypes = [typeof(ReportKey<>), typeof(ReportKey<,>), typeof(ReportKey<,,>)];

    private static readonly MethodInfo FetchMethod =
        typeof(ReportDataset<TSource, TRow>).GetMethod(nameof(FetchAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    private static readonly HashSet<string> Aggregates = [ReportAggregates.Count, ReportAggregates.Sum, ReportAggregates.Avg, ReportAggregates.Min, ReportAggregates.Max];

    private static readonly HashSet<string> Charts = [ReportChartTypes.None, ReportChartTypes.Bar, ReportChartTypes.Line, ReportChartTypes.StackedBar];

    private readonly GridDefinition<TSource, TRow> _grid;
    private readonly Func<ICurrentUser, IQueryable<TSource>?> _source;
    private readonly Dictionary<string, FieldEntry> _fields;
    private readonly DatasetDto _description;

    /// <param name="source">The caller's rows (scoped to a college user's college), or null when the caller may not use the dataset.</param>
    public ReportDataset(
        string name, string label, GridDefinition<TSource, TRow> grid, Func<ICurrentUser, IQueryable<TSource>?> source, params ReportDatasetField[] fields)
    {
        Name = name;
        Label = label;
        _grid = grid;
        _source = source;
        _fields = new Dictionary<string, FieldEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in fields)
        {
            var gridField = grid.Find(field.Key) ?? throw new InvalidOperationException($"Grid {grid.Name} has no field {field.Key}.");
            if (field.Aggregate && !IsNumber(gridField.CoreType))
            {
                throw new InvalidOperationException($"Field {field.Key} of grid {grid.Name} is not a number, so it cannot be aggregated.");
            }

            _fields[gridField.Name] = new FieldEntry(field, gridField, field.Type ?? TypeOf(gridField.CoreType));
        }

        _description = new DatasetDto(name, label, fields.Select(f =>
        {
            var (field, gridField, type) = _fields[f.Key];
            return new DatasetFieldDto(gridField.Name, gridField.DisplayName, type, field.Group, field.Aggregate, OptionsOf(gridField.CoreType));
        }).ToList());
    }

    public string Name { get; }

    public string Label { get; }

    public bool IsOpenTo(ICurrentUser user) => _source(user) is not null;

    public DatasetDto Describe() => _description;

    public ServiceResult? Check(ReportBuilderQuery query)
    {
        var errors = new Dictionary<string, string[]>();
        var rows = query.Rows.Select(r => r?.Trim() ?? string.Empty).ToList();
        var columns = query.Columns.Select(c => c?.Trim() ?? string.Empty).ToList();

        foreach (var key in rows.Concat(columns))
        {
            if (Unknown(key, group: true) is { } unknown) return unknown;
        }

        if (rows.Count == 0) errors["rows"] = ["Choose at least one field for rows."];
        else if (rows.Count + columns.Count > MaxGroupFields) errors["columns"] = [$"Choose at most {MaxGroupFields} fields for rows and columns together."];
        else if (rows.Concat(columns).Distinct(StringComparer.OrdinalIgnoreCase).Count() < rows.Count + columns.Count)
        {
            errors["columns"] = ["Use each field once, in rows or in columns."];
        }

        if (query.Values.Count > MaxValues) errors["values"] = [$"Choose at most {MaxValues} values."];
        foreach (var value in query.Values)
        {
            var aggregate = value.Aggregate?.Trim().ToLowerInvariant() ?? string.Empty;
            if (!Aggregates.Contains(aggregate))
            {
                errors["values"] = [$"'{Clip(value.Aggregate)}' is not a value type. Use count, sum, avg, min or max."];
            }
            else if (aggregate != ReportAggregates.Count && Unknown(value.Field?.Trim() ?? string.Empty, group: false) is { } unknown)
            {
                return unknown;
            }
        }

        foreach (var filter in query.Filters)
        {
            if (Unknown(filter.Field?.Trim() ?? string.Empty, group: true) is { } unknown) return unknown;
        }

        if (errors.Count == 0)
        {
            try
            {
                GridQueryBuilder.Plan(_grid, new GridQuery { Filter = GridFilters(query) });
            }
            catch (GridQueryException exception)
            {
                errors["filters"] = [exception.Message];
            }
        }

        if (!Charts.Contains(query.ChartType?.Trim() ?? ReportChartTypes.None))
        {
            errors["chartType"] = ["Choose bar, line, stackedBar or none."];
        }

        return errors.Count > 0 ? ServiceResult.ValidationFailed(errors) : null;
    }

    public async Task<ServiceResult<ReportTable>> RunAsync(
        ReportBuilderQuery query, ICurrentUser user, IGridQueryExecutor executor, CancellationToken cancellationToken)
    {
        var source = _source(user) ?? throw new InvalidOperationException($"The caller may not use the {Name} dataset.");
        var plan = GridQueryBuilder.Plan(_grid, new GridQuery { Filter = GridFilters(query) });
        var filtered = GridQueryBuilder.Filtered(source, plan);

        var rowFields = query.Rows.Select(r => _fields[r.Trim()]).ToList();
        var columnFields = query.Columns.Select(c => _fields[c.Trim()]).ToList();
        var values = (query.Values.Count == 0 ? new List<ReportValueDef> { new() } : query.Values)
            .Select(v =>
            {
                var aggregate = v.Aggregate.Trim().ToLowerInvariant();
                return new ValuePlan(aggregate, aggregate == ReportAggregates.Count ? null : _fields[v.Field!.Trim()]);
            })
            .ToList();

        var grouped = GroupQuery(filtered, rowFields.Concat(columnFields).Select(f => f.Grid).ToList(), values);
        var groups = await (Task<IReadOnlyList<IReportGroup>>)FetchMethod.MakeGenericMethod(grouped.ElementType).Invoke(null, [grouped, executor, cancellationToken])!;
        if (groups.Count > MaxGroups)
        {
            return ServiceResult<ReportTable>.Invalid(ErrorCodes.ReportTooManyGroups, "Too many groups. Add a filter or choose fewer fields.");
        }

        return Shape(query, groups, rowFields.Select(f => f.Grid).ToList(), columnFields.Select(f => f.Grid).ToList(), values);
    }

    // ---------- checks ----------

    private ServiceResult? Unknown(string key, bool group)
    {
        if (_fields.TryGetValue(key, out var field) && (group ? field.Field.Group : field.Field.Aggregate)) return null;
        var message = _fields.ContainsKey(key)
            ? $"'{Clip(key)}' cannot be {(group ? "grouped or filtered" : "summed or averaged")} in the {Label} dataset."
            : $"'{Clip(key)}' is not a field of the {Label} dataset.";
        return ServiceResult.Invalid(ErrorCodes.ReportFieldUnknown, message);
    }

    private static string Clip(string? text) => text is { Length: > 60 } ? text[..60] : text ?? string.Empty;

    /// <summary>The filters as grid filter strings (<c>field:op:value</c>); <c>between</c> is a gte and an lte.</summary>
    private string[] GridFilters(ReportBuilderQuery query)
    {
        var filters = new List<string>();
        foreach (var filter in query.Filters)
        {
            var field = _fields[filter.Field.Trim()].Grid.Name;
            var values = filter.Values ?? [];
            var op = filter.Op?.Trim().ToLowerInvariant();
            switch (op)
            {
                case ReportFilterOps.Eq or ReportFilterOps.Gte or ReportFilterOps.Lte when values.Count == 1:
                    filters.Add($"{field}:{op}:{values[0]}");
                    break;
                case ReportFilterOps.In when values.Count > 0:
                    filters.Add($"{field}:{GridQueryBuilder.OpIn}:{string.Join('|', values.Select(Escape))}");
                    break;
                case ReportFilterOps.Between when values.Count == 2:
                    filters.Add($"{field}:{GridQueryBuilder.OpGte}:{values[0]}");
                    filters.Add($"{field}:{GridQueryBuilder.OpLte}:{values[1]}");
                    break;
                case ReportFilterOps.Eq or ReportFilterOps.Gte or ReportFilterOps.Lte or ReportFilterOps.In or ReportFilterOps.Between:
                    throw new GridQueryException(field, $"Give {(op == ReportFilterOps.Between ? "two values" : op == ReportFilterOps.In ? "at least one value" : "one value")} to filter '{field}' with '{op}'.");
                default:
                    throw new GridQueryException(field, $"'{Clip(filter.Op)}' is not a filter operator. Use eq, in, gte, lte or between.");
            }
        }

        return [.. filters];
    }

    private static string Escape(string value) => value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("|", "\\|", StringComparison.Ordinal);

    // ---------- the query: one GROUP BY with every aggregate ----------

    private static IQueryable GroupQuery(IQueryable<TSource> source, List<GridField<TSource>> groupFields, List<ValuePlan> values)
    {
        var row = Expression.Parameter(typeof(TSource), "row");
        var parts = groupFields.Select(f => DayOf(Rebind(f.Selector, row), f)).ToList();
        var keyType = KeyTypes[parts.Count - 1].MakeGenericType(parts.Select(p => p.Type).ToArray());
        var members = Enumerable.Range(1, parts.Count).Select(i => (MemberInfo)keyType.GetProperty($"K{i}")!).ToList();
        var keyLambda = Expression.Lambda(Expression.New(keyType.GetConstructors()[0], parts, members), row);

        var groupingType = typeof(IGrouping<,>).MakeGenericType(keyType, typeof(TSource));
        var groupBy = Expression.Call(typeof(Queryable), nameof(Queryable.GroupBy), [typeof(TSource), keyType], source.Expression, Expression.Quote(keyLambda));

        var group = Expression.Parameter(groupingType, "g");
        var count = Expression.Call(typeof(Enumerable), nameof(Enumerable.Count), [typeof(TSource)], group);
        var aggregates = values.Select(v => v.Field is null ? (Expression)count : Aggregate(group, v.Aggregate, v.Field.Grid)).ToList();
        while (aggregates.Count < MaxValues) aggregates.Add(count);

        var groupType = typeof(ReportGroup<,,,,,>).MakeGenericType([keyType, .. aggregates.Select(a => a.Type)]);
        var bindings = new List<MemberBinding>
        {
            Expression.Bind(groupType.GetProperty(KeyProperty)!, Expression.Property(group, KeyProperty)),
            Expression.Bind(groupType.GetProperty(nameof(IReportGroup.Count))!, count),
        };
        bindings.AddRange(aggregates.Select((a, i) => (MemberBinding)Expression.Bind(groupType.GetProperty($"V{i}")!, a)));
        var selectLambda = Expression.Lambda(Expression.MemberInit(Expression.New(groupType), bindings), group);

        var select = Expression.Call(typeof(Queryable), nameof(Queryable.Select), [groupingType, groupType], groupBy, Expression.Quote(selectLambda));
        var take = Expression.Call(typeof(Queryable), nameof(Queryable.Take), [groupType], select, Expression.Constant(MaxGroups + 1));
        return source.Provider.CreateQuery(take);
    }

    /// <summary><c>g.Sum(row =&gt; row.Field)</c> and the like; the result keeps its natural type (an int sum is an int).</summary>
    private static Expression Aggregate(ParameterExpression group, string aggregate, GridField<TSource> field)
    {
        var row = Expression.Parameter(typeof(TSource), "x");
        var selector = Expression.Lambda(Rebind(field.Selector, row), row);
        var method = aggregate switch
        {
            ReportAggregates.Sum => nameof(Enumerable.Sum),
            ReportAggregates.Avg => nameof(Enumerable.Average),
            ReportAggregates.Min => nameof(Enumerable.Min),
            _ => nameof(Enumerable.Max),
        };
        return Expression.Call(typeof(Enumerable), method, [typeof(TSource)], group, selector);
    }

    private static Expression Rebind(LambdaExpression selector, ParameterExpression row) => new Rebinder(selector.Parameters[0], row).Visit(selector.Body);

    /// <summary>A date and time groups by its UTC day (the date part), as grid values count by day.</summary>
    private static Expression DayOf(Expression body, GridField<TSource> field)
    {
        if (field.CoreType != typeof(DateTime)) return body;
        if (field.ValueType == typeof(DateTime)) return Expression.Property(body, nameof(DateTime.Date));
        var day = Expression.Convert(Expression.Property(Expression.Property(body, nameof(Nullable<DateTime>.Value)), nameof(DateTime.Date)), typeof(DateTime?));
        return Expression.Condition(Expression.Property(body, nameof(Nullable<DateTime>.HasValue)), day, Expression.Constant(null, typeof(DateTime?)));
    }

    private static async Task<IReadOnlyList<IReportGroup>> FetchAsync<TGroup>(IQueryable<TGroup> query, IGridQueryExecutor executor, CancellationToken cancellationToken)
        where TGroup : IReportGroup =>
        (await executor.ToListAsync(query, cancellationToken)).Cast<IReportGroup>().ToList();

    // ---------- shaping: rows, pivot columns, totals and the chart ----------

    private static ServiceResult<ReportTable> Shape(
        ReportBuilderQuery query, IReadOnlyList<IReportGroup> groups, List<GridField<TSource>> rowFields, List<GridField<TSource>> columnFields,
        List<ValuePlan> values)
    {
        var comparer = ReportKeyComparer.Instance;
        var rowKeyCount = rowFields.Count;
        object?[] RowKey(IReportGroup g) => g.KeyValues[..rowKeyCount];
        object?[] ColumnKey(IReportGroup g) => g.KeyValues[rowKeyCount..];

        List<object?[]> columnKeys = columnFields.Count == 0 ? [[]] : groups.Select(ColumnKey).Distinct(comparer).Order(comparer).ToList();
        if (columnFields.Count > 0 && columnKeys.Count * values.Count > MaxPivotColumns)
        {
            return ServiceResult<ReportTable>.Invalid(ErrorCodes.ReportTooManyGroups, "Too many groups. Add a filter or choose fewer fields.");
        }

        var columns = rowFields
            .Select(f => new ReportColumnDto(f.Name, f.DisplayName, IsDate(f.CoreType) ? ReportColumnTypes.Date : ReportColumnTypes.Text))
            .ToList();
        var valueColumns = new List<(ReportColumnDto Column, object?[] ColumnKey, int Value)>();
        for (var c = 0; c < columnKeys.Count; c++)
        {
            for (var v = 0; v < values.Count; v++)
            {
                var valueLabel = ValueLabel(values[v]);
                var (key, label) = columnFields.Count == 0
                    ? ($"v{v}", valueLabel)
                    : ($"c{c}v{v}", values.Count == 1 ? KeyLabel(columnKeys[c]) : $"{KeyLabel(columnKeys[c])}: {valueLabel}");
                var type = values[v].Field is { Type: ReportFieldTypes.Money } && values[v].Aggregate != ReportAggregates.Count
                    ? ReportColumnTypes.Money
                    : ReportColumnTypes.Number;
                valueColumns.Add((new ReportColumnDto(key, label, type), columnKeys[c], v));
            }
        }

        columns.AddRange(valueColumns.Select(v => v.Column));

        var cells = groups.ToDictionary(g => (Row: new KeyBox(RowKey(g)), Column: new KeyBox(ColumnKey(g))));
        var rowKeys = groups.Select(RowKey).Distinct(comparer).Order(comparer).ToList();
        var rows = new List<IReadOnlyDictionary<string, object?>>(Math.Min(rowKeys.Count, MaxResultRows));
        var totals = valueColumns
            .Where(v => values[v.Value].Aggregate is ReportAggregates.Count or ReportAggregates.Sum)
            .ToDictionary(v => v.Column.Key, _ => 0m);

        foreach (var rowKey in rowKeys)
        {
            var row = new Dictionary<string, object?>();
            for (var i = 0; i < rowFields.Count; i++)
            {
                row[rowFields[i].Name] = Cell(rowFields[i], rowKey[i]);
            }

            foreach (var (column, columnKey, v) in valueColumns)
            {
                var additive = values[v].Aggregate is ReportAggregates.Count or ReportAggregates.Sum;
                var value = cells.TryGetValue((new KeyBox(rowKey), new KeyBox(columnKey)), out var group)
                    ? Number(group.Values[v], values[v].Aggregate)
                    : additive ? 0 : null;
                if (additive && value is not null) totals[column.Key] += System.Convert.ToDecimal(value, CultureInfo.InvariantCulture);
                row[column.Key] = value;
            }

            if (rows.Count < MaxResultRows) rows.Add(row);
        }

        ChartSpecDto? chart = null;
        var chartType = query.ChartType?.Trim() ?? ReportChartTypes.None;
        if (chartType != ReportChartTypes.None && rowFields.Count == 1)
        {
            chart = new ChartSpecDto(
                chartType,
                rowFields[0].Name,
                valueColumns.Where(v => v.Value == 0).Select(v => new ChartSeriesDto(v.Column.Key, v.Column.Label)).ToList());
        }

        return ServiceResult<ReportTable>.Ok(new ReportTable(
            Applied(query), chart, columns, rows, totals.Count > 0 ? totals : null, rowKeys.Count, rowKeys.Count > MaxResultRows));
    }

    /// <summary>The filters used, by field: "in Submitted, Delivered", "between 2026-12-01 and 2026-12-15".</summary>
    private static Dictionary<string, string> Applied(ReportBuilderQuery query)
    {
        var applied = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var filter in query.Filters)
        {
            var op = filter.Op.Trim().ToLowerInvariant();
            var text = op == ReportFilterOps.Between ? $"between {filter.Values[0]} and {filter.Values[1]}" : $"{op} {string.Join(", ", filter.Values)}";
            var key = filter.Field.Trim();
            applied[applied.ContainsKey(key) ? $"{key} ({applied.Count + 1})" : key] = text;
        }

        return applied;
    }

    private static object? Cell(GridField<TSource> field, object? value) =>
        IsDate(field.CoreType) ? value is null ? null : GridLabels.ValueOf(value) : GridLabels.LabelOf(value);

    private static string KeyLabel(object?[] key) => string.Join(" / ", key.Select(GridLabels.LabelOf));

    private static string ValueLabel(ValuePlan value) =>
        value.Field is not { } field
            ? "Count"
            : value.Aggregate switch
            {
                ReportAggregates.Sum => $"Sum of {field.Grid.DisplayName}",
                ReportAggregates.Avg => $"Average of {field.Grid.DisplayName}",
                ReportAggregates.Min => $"Lowest {field.Grid.DisplayName}",
                _ => $"Highest {field.Grid.DisplayName}",
            };

    /// <summary>An aggregate as sent: whole numbers stay whole; an average is rounded to one decimal.</summary>
    private static object? Number(object? value, string aggregate) => value switch
    {
        null => null,
        double d when aggregate == ReportAggregates.Avg => Math.Round((decimal)d, AverageDecimals, MidpointRounding.AwayFromZero),
        decimal m when aggregate == ReportAggregates.Avg => Math.Round(m, AverageDecimals, MidpointRounding.AwayFromZero),
        double d => (decimal)d,
        _ => value,
    };

    private static bool IsNumber(Type type) => type == typeof(int) || type == typeof(long) || type == typeof(decimal) || type == typeof(double);

    private static bool IsDate(Type type) => type == typeof(DateTime) || type == typeof(DateOnly);

    private static string TypeOf(Type type) => type switch
    {
        _ when type.IsEnum => ReportFieldTypes.Enum,
        _ when type == typeof(bool) => ReportFieldTypes.Boolean,
        _ when IsNumber(type) => ReportFieldTypes.Number,
        _ when IsDate(type) => ReportFieldTypes.Date,
        _ => ReportFieldTypes.Text,
    };

    private static List<LookupItemDto>? OptionsOf(Type type) => type switch
    {
        _ when type.IsEnum => Enum.GetValues(type).Cast<object>().Select(v => new LookupItemDto(GridLabels.ValueOf(v), GridLabels.LabelOf(v))).ToList(),
        _ when type == typeof(bool) => [new("true", GridLabels.Yes), new("false", GridLabels.No)],
        _ => null,
    };

    private sealed record FieldEntry(ReportDatasetField Field, GridField<TSource> Grid, string Type);

    /// <summary>One value to compute: the aggregate, and its field (none for count).</summary>
    private sealed record ValuePlan(string Aggregate, FieldEntry? Field);

    /// <summary>A key as a dictionary key: equal when every value is equal.</summary>
    private readonly record struct KeyBox(object?[] Values)
    {
        public bool Equals(KeyBox other) => ReportKeyComparer.Instance.Equals(Values, other.Values);

        public override int GetHashCode() => ReportKeyComparer.Instance.GetHashCode(Values);
    }

    private sealed class Rebinder(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }
}
