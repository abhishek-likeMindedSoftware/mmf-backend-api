using System.Linq.Expressions;
using System.Reflection;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;

namespace MyMassFuture.Application.Services.Grid;

/// <inheritdoc cref="IGridService"/>
public sealed class GridService : IGridService
{
    public const int ExportRowLimit = 50_000;
    public const int ValuesLimit = 200;
    public const string ExportedAction = "Grid.Exported";
    public const string AuditEntityName = "Grid";

    private static readonly MethodInfo CountByCoreMethod =
        typeof(GridService).GetMethod(nameof(CountByCoreAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private readonly IGridQueryExecutor _executor;
    private readonly IAuditContext _auditContext;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public GridService(IGridQueryExecutor executor, IAuditContext auditContext, IUnitOfWork unitOfWork, IClock clock)
    {
        _executor = executor;
        _auditContext = auditContext;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public async Task<ServiceResult<GridResult<TRow>>> PageAsync<TSource, TRow>(
        GridDefinition<TSource, TRow> grid, IQueryable<TSource> source, GridQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(source);
        GridQueryPlan<TSource> plan;
        try
        {
            plan = GridQueryBuilder.Plan(grid, query);
        }
        catch (GridQueryException ex)
        {
            return ServiceResult<GridResult<TRow>>.ValidationFailed(Errors(ex), ex.Message);
        }

        var filtered = GridQueryBuilder.Filtered(source, plan);
        var total = await _executor.CountAsync(filtered, cancellationToken);
        var skip = (long)(plan.Page - 1) * plan.PageSize;

        IReadOnlyList<TRow> items = [];
        if (skip < total)
        {
            // Step 1: the page's keys, so computed columns are not evaluated for rows outside the page.
            var keys = await _executor.ToListAsync(
                GridQueryBuilder.Ordered(filtered, plan, grid.Key).Skip((int)skip).Take(plan.PageSize).Select(grid.Key), cancellationToken);

            // Step 2: those rows, put back in the key order.
            var rows = await _executor.ToListAsync(source.Where(GridQueryBuilder.KeyIn(grid.Key, keys)), cancellationToken);
            var byKey = rows.ToDictionary(grid.ReadKey);
            items = keys.Where(byKey.ContainsKey).Select(k => grid.Map(byKey[k])).ToList();
        }

        IReadOnlyList<GridGroupDto>? groups = null;
        if (plan.Group is { } group)
        {
            var counts = await CountByAsync(filtered, group, plan.Sort[0].Descending, take: null, skipBlank: false, cancellationToken);
            groups = counts.Select(c => new GridGroupDto(GridLabels.ValueOf(c.Key), GridLabels.LabelOf(c.Key), c.Count)).ToList();
        }

        return ServiceResult<GridResult<TRow>>.Ok(new GridResult<TRow>
        {
            Items = items,
            Page = plan.Page,
            PageSize = plan.PageSize,
            TotalCount = total,
            Groups = groups,
        });
    }

    public async Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> ValuesAsync<TSource, TRow>(
        GridDefinition<TSource, TRow> grid, IQueryable<TSource> source, GridValuesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(query);
        GridField<TSource> field;
        GridQueryPlan<TSource> plan;
        try
        {
            field = GridQueryBuilder.Require(grid, query.Field, GridFieldUse.Filter, "list the values of");

            // Filters on the same field are ignored, so the checklist keeps every choice.
            plan = GridQueryBuilder.Plan(grid, query, ignoreFiltersOn: field.Name);
        }
        catch (GridQueryException ex)
        {
            return ServiceResult<IReadOnlyList<ColumnValueDto>>.ValidationFailed(Errors(ex), ex.Message);
        }

        if (field.IsList)
        {
            return ServiceResult<IReadOnlyList<ColumnValueDto>>.Ok(
                await ListValuesAsync(GridQueryBuilder.Filtered(source, plan), field, cancellationToken));
        }

        var fewValues = field.CoreType.IsEnum || field.CoreType == typeof(bool);
        var counts = await CountByAsync(
            GridQueryBuilder.Filtered(source, plan), field, descending: false, take: fewValues ? null : ValuesLimit, skipBlank: true, cancellationToken);
        IReadOnlyList<ColumnValueDto> values = counts
            .Select(c => new ColumnValueDto(GridLabels.ValueOf(c.Key), GridLabels.LabelOf(c.Key), c.Count))
            .OrderBy(v => v.Label, StringComparer.OrdinalIgnoreCase)
            .ThenBy(v => v.Value, StringComparer.Ordinal)
            .ToList();
        return ServiceResult<IReadOnlyList<ColumnValueDto>>.Ok(values);
    }

    public async Task<ServiceResult<GridFile>> ExportAsync<TSource, TRow>(
        GridDefinition<TSource, TRow> grid, IQueryable<TSource> source, GridExportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(query);
        GridQueryPlan<TSource> plan;
        GridExportFormat format;
        IReadOnlyList<GridField<TSource>> columns;
        try
        {
            plan = GridQueryBuilder.Plan(grid, query);
            format = ParseFormat(query.Format);
            columns = ExportColumns(grid, query.Columns);
        }
        catch (GridQueryException ex)
        {
            return ServiceResult<GridFile>.ValidationFailed(Errors(ex), ex.Message);
        }

        var filtered = GridQueryBuilder.Filtered(source, plan);
        var total = await _executor.CountAsync(filtered, cancellationToken);
        if (total > ExportRowLimit)
        {
            return ServiceResult<GridFile>.Invalid(
                ErrorCodes.ExportTooLarge,
                $"This export would have {total:N0} rows. Narrow the filters to {ExportRowLimit:N0} rows or fewer.",
                new { rowCount = total, limit = ExportRowLimit });
        }

        var rows = await _executor.ToListAsync(GridQueryBuilder.Ordered(filtered, plan, grid.Key).Take(ExportRowLimit), cancellationToken);
        var content = GridFileWriter.Write(format, grid.Name, columns, rows);

        _auditContext.AddAction(
            ExportedAction, AuditEntityName, Guid.Empty, fieldName: grid.Name,
            newValue: $"{rows.Count} rows; format={GridFileWriter.Extension(format)}; {Describe(query, columns)}");
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var fileName = $"{grid.Name}-{EasternTime.DateOf(_clock.UtcNow):yyyy-MM-dd}.{GridFileWriter.Extension(format)}";
        return ServiceResult<GridFile>.Ok(new GridFile(fileName, GridFileWriter.ContentType(format), content));
    }

    private static Dictionary<string, string[]> Errors(GridQueryException ex) => new() { [ex.Field] = [ex.Message] };

    private static GridExportFormat ParseFormat(string? format) => format?.Trim().ToLowerInvariant() switch
    {
        null or "" or "csv" => GridExportFormat.Csv,
        "xlsx" => GridExportFormat.Xlsx,
        _ => throw new GridQueryException("format", "Export as csv or xlsx."),
    };

    private static IReadOnlyList<GridField<TSource>> ExportColumns<TSource, TRow>(GridDefinition<TSource, TRow> grid, string? columns)
    {
        var names = (columns ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (names.Length == 0)
        {
            return grid.Fields.Where(f => f.Can(GridFieldUse.Export)).ToList();
        }

        return names.Select(n => GridQueryBuilder.Require(grid, n, GridFieldUse.Export, "export")).Distinct().ToList();
    }

    /// <summary>The query, for the audit row.</summary>
    private static string Describe<TSource>(GridQuery query, IReadOnlyList<GridField<TSource>> columns)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            parts.Add($"q={query.Q.Trim()}");
        }

        parts.AddRange((query.Filter ?? []).Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => $"filter={f}"));
        if (!string.IsNullOrWhiteSpace(query.Sort))
        {
            parts.Add($"sort={query.Sort}");
        }

        if (!string.IsNullOrWhiteSpace(query.GroupBy))
        {
            parts.Add($"groupBy={query.GroupBy}");
        }

        parts.Add($"columns={string.Join(',', columns.Select(c => c.Name))}");
        return string.Join("; ", parts);
    }

    /// <summary>Counts per item of a list field, in SQL (one row per item, then grouped), labelled by the field.</summary>
    private async Task<IReadOnlyList<ColumnValueDto>> ListValuesAsync<TSource>(
        IQueryable<TSource> source, GridField<TSource> field, CancellationToken cancellationToken)
    {
        var items = (Expression<Func<TSource, IEnumerable<string>>>)field.Selector;
        var counts = source
            .SelectMany(items)
            .Where(item => item != null && item != string.Empty)
            .GroupBy(item => item)
            .Select(g => new GridCount<string> { Key = g.Key, Count = g.Count() })
            .OrderBy(c => c.Key)
            .Take(ValuesLimit);
        var list = await _executor.ToListAsync(counts, cancellationToken);
        return list
            .Select(c => new ColumnValueDto(c.Key, field.ItemLabel(c.Key), c.Count))
            .OrderBy(v => v.Label, StringComparer.OrdinalIgnoreCase)
            .ThenBy(v => v.Value, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Counts per value of a field, in SQL. Dates and times count by day.</summary>
    private async Task<List<(object? Key, int Count)>> CountByAsync<TSource>(
        IQueryable<TSource> source, GridField<TSource> field, bool descending, int? take, bool skipBlank, CancellationToken cancellationToken)
    {
        var parameter = field.Selector.Parameters[0];
        var body = field.Selector.Body;
        if (skipBlank && field.CanBeNull)
        {
            Expression notBlank = Expression.NotEqual(body, Expression.Constant(null, field.ValueType));
            if (field.CoreType == typeof(string))
            {
                notBlank = Expression.AndAlso(notBlank, Expression.NotEqual(body, Expression.Constant(string.Empty)));
            }

            source = source.Where(Expression.Lambda<Func<TSource, bool>>(notBlank, parameter));
        }

        var selector = Expression.Lambda(DayOf(body, field), parameter);
        var method = CountByCoreMethod.MakeGenericMethod(typeof(TSource), selector.ReturnType);
        return await (Task<List<(object? Key, int Count)>>)method.Invoke(this, [source, selector, descending, take, cancellationToken])!;
    }

    private static Expression DayOf<TSource>(Expression body, GridField<TSource> field)
    {
        if (field.CoreType != typeof(DateTime))
        {
            return body;
        }

        if (field.ValueType == typeof(DateTime))
        {
            return Expression.Property(body, nameof(DateTime.Date));
        }

        var day = Expression.Convert(Expression.Property(Expression.Property(body, nameof(Nullable<DateTime>.Value)), nameof(DateTime.Date)), typeof(DateTime?));
        return Expression.Condition(Expression.Property(body, nameof(Nullable<DateTime>.HasValue)), day, Expression.Constant(null, typeof(DateTime?)));
    }

    private async Task<List<(object? Key, int Count)>> CountByCoreAsync<TSource, TKey>(
        IQueryable<TSource> source, Expression<Func<TSource, TKey>> selector, bool descending, int? take, CancellationToken cancellationToken)
    {
        var counts = source.GroupBy(selector).Select(g => new GridCount<TKey> { Key = g.Key, Count = g.Count() });
        counts = descending ? counts.OrderByDescending(c => c.Key) : counts.OrderBy(c => c.Key);
        if (take is { } limit)
        {
            counts = counts.Take(limit);
        }

        var list = await _executor.ToListAsync(counts, cancellationToken);
        return list.Select(c => ((object?)c.Key, c.Count)).ToList();
    }

    private sealed class GridCount<TKey>
    {
        public TKey Key { get; init; } = default!;

        public int Count { get; init; }
    }
}
