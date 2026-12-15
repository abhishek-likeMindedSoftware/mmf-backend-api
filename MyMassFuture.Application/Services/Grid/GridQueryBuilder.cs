using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using MyMassFuture.Shared.DTOs.Grid;

namespace MyMassFuture.Application.Services.Grid;

/// <summary>One parsed <c>filter=field:op:value</c>.</summary>
public sealed record GridFilter<TSource>(GridField<TSource> Field, Expression<Func<TSource, bool>> Predicate);

/// <summary>One sort level.</summary>
public sealed record GridSortLevel<TSource>(GridField<TSource> Field, bool Descending);

/// <summary>A validated grid query: what to filter, search, sort, group and which page to read.</summary>
public sealed record GridQueryPlan<TSource>(
    IReadOnlyList<GridFilter<TSource>> Filters,
    Expression<Func<TSource, bool>>? Search,
    IReadOnlyList<GridSortLevel<TSource>> Sort,
    GridField<TSource>? Group,
    int Page,
    int PageSize);

/// <summary>
/// Parses the grid query string (DHE_CONSOLE_PLAN.md section 8.1) into LINQ expressions over the grid's source row.
/// The expressions translate to SQL in EF Core (SQL Server and SQLite) and also run over an in-memory list. Every
/// filter value is a parameter, never a literal, so SQL Server reuses query plans. Invalid input throws
/// <see cref="GridQueryException"/> naming the field.
/// </summary>
public static class GridQueryBuilder
{
    public const string OpEq = "eq";
    public const string OpNe = "ne";
    public const string OpIn = "in";
    public const string OpContains = "contains";
    public const string OpGte = "gte";
    public const string OpLte = "lte";
    public const string OpIsNull = "isnull";
    public const string OpNotNull = "notnull";

    private const string FilterParameter = "filter";
    private const string SortParameter = "sort";

    public static GridQueryPlan<TSource> Plan<TSource, TRow>(GridDefinition<TSource, TRow> grid, GridQuery query, string? ignoreFiltersOn = null)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(query);

        if (query.Page < 1)
        {
            throw new GridQueryException(nameof(query.Page).ToLowerInvariant(), "Page must be 1 or more.");
        }

        if (query.PageSize is < 1 or > GridQuery.MaxPageSize)
        {
            throw new GridQueryException("pageSize", $"Page size must be from 1 to {GridQuery.MaxPageSize}.");
        }

        var filters = new List<GridFilter<TSource>>();
        foreach (var text in query.Filter ?? [])
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            var filter = ParseFilter(grid, text);
            if (!string.Equals(filter.Field.Name, ignoreFiltersOn, StringComparison.OrdinalIgnoreCase))
            {
                filters.Add(filter);
            }
        }

        GridField<TSource>? group = null;
        if (!string.IsNullOrWhiteSpace(query.GroupBy))
        {
            group = Require(grid, query.GroupBy, GridFieldUse.Group, "group by");
        }

        return new GridQueryPlan<TSource>(filters, SearchPredicate(grid, query.Q), SortLevels(grid, query.Sort, group), group, query.Page, query.PageSize);
    }

    /// <summary>A declared field that allows <paramref name="use"/>, or a <see cref="GridQueryException"/>.</summary>
    public static GridField<TSource> Require<TSource, TRow>(GridDefinition<TSource, TRow> grid, string? name, GridFieldUse use, string verb)
    {
        var field = grid.Find(name) ?? throw new GridQueryException(string.IsNullOrWhiteSpace(name) ? "field" : name.Trim(), $"'{name}' is not a field of this grid.");
        return field.Can(use) ? field : throw new GridQueryException(field.Name, $"You cannot {verb} '{field.Name}'.");
    }

    /// <summary>Applies the filters and the quick search.</summary>
    public static IQueryable<TSource> Filtered<TSource>(IQueryable<TSource> source, GridQueryPlan<TSource> plan)
    {
        foreach (var filter in plan.Filters)
        {
            source = source.Where(filter.Predicate);
        }

        return plan.Search is null ? source : source.Where(plan.Search);
    }

    /// <summary>Orders by every sort level; the key is the last one, so pages never overlap or skip rows.</summary>
    public static IQueryable<TSource> Ordered<TSource>(IQueryable<TSource> source, GridQueryPlan<TSource> plan, Expression<Func<TSource, Guid>> key)
    {
        var expression = source.Expression;
        var first = true;
        foreach (var level in plan.Sort)
        {
            expression = OrderCall(expression, level.Field.Selector, level.Descending, first, typeof(TSource));
            first = false;
        }

        expression = OrderCall(expression, key, descending: false, first, typeof(TSource));
        return source.Provider.CreateQuery<TSource>(expression);
    }

    /// <summary><c>row =&gt; keys.Contains(row.Key)</c>, with the keys as one parameter.</summary>
    public static Expression<Func<TSource, bool>> KeyIn<TSource>(Expression<Func<TSource, Guid>> key, List<Guid> keys)
    {
        var contains = Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [typeof(Guid)], Parameter(keys, typeof(List<Guid>)), key.Body);
        return Expression.Lambda<Func<TSource, bool>>(contains, key.Parameters);
    }

    /// <summary>A typed parameter holding <paramref name="value"/> (EF Core sends captured values as SQL parameters).</summary>
    public static Expression Parameter(object? value, Type type)
    {
        var holder = Activator.CreateInstance(typeof(ValueHolder<>).MakeGenericType(type))!;
        var property = holder.GetType().GetProperty(nameof(ValueHolder<object>.Value))!;
        property.SetValue(holder, value);
        return Expression.Property(Expression.Constant(holder), property);
    }

    /// <summary>Splits an <c>in</c> list on unescaped <c>|</c>; <c>\|</c> and <c>\\</c> stand for <c>|</c> and <c>\</c>.</summary>
    public static IReadOnlyList<string> SplitList(string text)
    {
        var values = new List<string>();
        var current = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\\' && i + 1 < text.Length && text[i + 1] is '|' or '\\')
            {
                current.Append(text[++i]);
            }
            else if (c == '|')
            {
                values.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        values.Add(current.ToString());
        return values;
    }

    private static GridFilter<TSource> ParseFilter<TSource, TRow>(GridDefinition<TSource, TRow> grid, string text)
    {
        var parts = text.Split(':', 3);
        if (parts.Length < 2)
        {
            throw new GridQueryException(FilterParameter, $"'{text}' is not a filter. Use field:op:value.");
        }

        var field = Require(grid, parts[0], GridFieldUse.Filter, "filter on");
        var op = parts[1].Trim().ToLowerInvariant();
        var value = parts.Length == 3 ? parts[2] : null;
        return new GridFilter<TSource>(field, BuildPredicate(field, op, value));
    }

    private static Expression<Func<TSource, bool>> BuildPredicate<TSource>(GridField<TSource> field, string op, string? value)
    {
        if (field.IsList)
        {
            return Expression.Lambda<Func<TSource, bool>>(ListPredicate(field, op, value), field.Selector.Parameters);
        }

        var body = field.Selector.Body;
        Expression predicate = op switch
        {
            OpIsNull when field.CanBeNull => Expression.Equal(body, Expression.Constant(null, field.ValueType)),
            OpNotNull when field.CanBeNull => Expression.NotEqual(body, Expression.Constant(null, field.ValueType)),
            OpContains when field.CoreType == typeof(string) => ContainsText(body, Required(field, value)),
            OpEq => Equal(field, Convert(field, Required(field, value))),
            OpNe => Expression.Not(Equal(field, Convert(field, Required(field, value)))),
            OpIn => InList(field, Required(field, value)),
            OpGte when IsOrdered(field.CoreType) => Bound(field, Convert(field, Required(field, value)), lower: true),
            OpLte when IsOrdered(field.CoreType) => Bound(field, Convert(field, Required(field, value)), lower: false),
            OpEq or OpNe or OpIn or OpContains or OpGte or OpLte or OpIsNull or OpNotNull =>
                throw new GridQueryException(field.Name, $"'{field.Name}' cannot be filtered with '{op}'."),
            _ => throw new GridQueryException(field.Name, $"'{op}' is not a filter operator."),
        };

        return Expression.Lambda<Func<TSource, bool>>(predicate, field.Selector.Parameters);
    }

    /// <summary>A list field: <c>items.Any(item =&gt; ...)</c>, an EXISTS subquery in SQL.</summary>
    private static Expression ListPredicate<TSource>(GridField<TSource> field, string op, string? value)
    {
        var items = field.Selector.Body;
        return op switch
        {
            OpIsNull => Expression.Not(AnyItem(items, null)),
            OpNotNull => AnyItem(items, null),
            OpEq => AnyItem(items, item => Expression.Equal(item, Parameter(Required(field, value), typeof(string)))),
            OpNe => Expression.Not(AnyItem(items, item => Expression.Equal(item, Parameter(Required(field, value), typeof(string))))),
            OpIn => AnyItem(items, item => Expression.Call(
                typeof(Enumerable), nameof(Enumerable.Contains), [typeof(string)],
                Parameter(SplitList(Required(field, value)).Distinct().ToList(), typeof(List<string>)), item)),
            OpContains => AnyItem(items, item => ContainsText(item, Required(field, value))),
            OpGte or OpLte => throw new GridQueryException(field.Name, $"'{field.Name}' cannot be filtered with '{op}'."),
            _ => throw new GridQueryException(field.Name, $"'{op}' is not a filter operator."),
        };
    }

    /// <summary><c>items.Any()</c>, or <c>items.Any(item =&gt; test(item))</c>.</summary>
    private static Expression AnyItem(Expression items, Func<ParameterExpression, Expression>? test)
    {
        if (test is null)
        {
            return Expression.Call(typeof(Enumerable), nameof(Enumerable.Any), [typeof(string)], items);
        }

        var item = Expression.Parameter(typeof(string), "item");
        return Expression.Call(typeof(Enumerable), nameof(Enumerable.Any), [typeof(string)], items, Expression.Lambda<Func<string, bool>>(test(item), item));
    }

    private static Expression InList<TSource>(GridField<TSource> field, string text)
    {
        var values = SplitList(text).Select(v => Convert(field, v)).Distinct().ToList();
        return values.Select(v => Equal(field, v)).Aggregate(Expression.OrElse);
    }

    /// <summary>Equality; a date filter on a date and time field matches the whole UTC day.</summary>
    private static Expression Equal<TSource>(GridField<TSource> field, object value) =>
        field.CoreType == typeof(DateTime)
            ? Expression.AndAlso(Bound(field, value, lower: true), Bound(field, value, lower: false))
            : Expression.Equal(field.Selector.Body, Parameter(value, field.ValueType));

    /// <summary><c>gte</c> or <c>lte</c>; on a date and time field, from the start of the day or to the end of it.</summary>
    private static Expression Bound<TSource>(GridField<TSource> field, object value, bool lower)
    {
        var body = field.Selector.Body;
        if (field.CoreType == typeof(DateTime))
        {
            var day = (DateTime)value;
            return lower
                ? Expression.GreaterThanOrEqual(body, Parameter(day, field.ValueType))
                : Expression.LessThan(body, Parameter(day.AddDays(1), field.ValueType));
        }

        var parameter = Parameter(value, field.ValueType);
        return lower ? Expression.GreaterThanOrEqual(body, parameter) : Expression.LessThanOrEqual(body, parameter);
    }

    /// <summary><c>x != null &amp;&amp; x.ToLower().Contains(term)</c>: case insensitive on every provider and in memory.</summary>
    private static Expression ContainsText(Expression body, string term)
    {
        var lowered = Expression.Call(body, nameof(string.ToLower), Type.EmptyTypes);
        var contains = Expression.Call(lowered, nameof(string.Contains), Type.EmptyTypes, Parameter(term.ToLowerInvariant(), typeof(string)));
        return Expression.AndAlso(Expression.NotEqual(body, Expression.Constant(null, typeof(string))), contains);
    }

    private static Expression<Func<TSource, bool>>? SearchPredicate<TSource, TRow>(GridDefinition<TSource, TRow> grid, string? q)
    {
        var term = q?.Trim();
        if (string.IsNullOrEmpty(term) || grid.SearchFields.Count + grid.SearchLists.Count == 0)
        {
            return null;
        }

        var row = Expression.Parameter(typeof(TSource), "row");
        var body = grid.SearchFields
            .Select(column => ContainsText(new ParameterReplacer(column.Parameters[0], row).Visit(column.Body), term))
            .Concat(grid.SearchLists.Select(column =>
                AnyItem(new ParameterReplacer(column.Parameters[0], row).Visit(column.Body), item => ContainsText(item, term))))
            .Aggregate(Expression.OrElse);
        return Expression.Lambda<Func<TSource, bool>>(body, row);
    }

    private static List<GridSortLevel<TSource>> SortLevels<TSource, TRow>(GridDefinition<TSource, TRow> grid, string? sort, GridField<TSource>? group)
    {
        var requested = new List<GridSortLevel<TSource>>();
        foreach (var part in (sort ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var pieces = part.Split(':', 2, StringSplitOptions.TrimEntries);
            var field = Require(grid, pieces[0], GridFieldUse.Sort, "sort by");
            var direction = pieces.Length == 2 ? pieces[1].ToLowerInvariant() : "asc";
            if (direction is not ("asc" or "desc"))
            {
                throw new GridQueryException(SortParameter, $"Sort '{field.Name}' by asc or desc.");
            }

            if (requested.All(l => l.Field != field))
            {
                requested.Add(new GridSortLevel<TSource>(field, direction == "desc"));
            }
        }

        if (requested.Count == 0)
        {
            requested.AddRange(grid.DefaultSort.Select(s => new GridSortLevel<TSource>(grid.Find(s.Field)!, s.Descending)));
        }

        if (group is null)
        {
            return requested;
        }

        var groupLevel = requested.FirstOrDefault(l => l.Field == group) ?? new GridSortLevel<TSource>(group, Descending: false);
        return [groupLevel, .. requested.Where(l => l.Field != group)];
    }

    private static MethodCallExpression OrderCall(Expression source, LambdaExpression selector, bool descending, bool first, Type sourceType)
    {
        var method = (first, descending) switch
        {
            (true, false) => nameof(Queryable.OrderBy),
            (true, true) => nameof(Queryable.OrderByDescending),
            (false, false) => nameof(Queryable.ThenBy),
            (false, true) => nameof(Queryable.ThenByDescending),
        };
        return Expression.Call(typeof(Queryable), method, [sourceType, selector.ReturnType], source, Expression.Quote(selector));
    }

    private static string Required<TSource>(GridField<TSource> field, string? value) =>
        value ?? throw new GridQueryException(field.Name, $"Give a value to filter '{field.Name}'.");

    private static bool IsOrdered(Type type) =>
        type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(decimal) || type == typeof(double) ||
        type == typeof(DateTime) || type == typeof(DateOnly);

    /// <summary>Converts filter text to the field's type, or throws naming the field.</summary>
    private static object Convert<TSource>(GridField<TSource> field, string text)
    {
        var type = field.CoreType;
        var invariant = CultureInfo.InvariantCulture;
        object? value = type switch
        {
            _ when type == typeof(string) => text,
            _ when type.IsEnum => !text.Any(char.IsAsciiDigit) && Enum.TryParse(type, text.Trim(), ignoreCase: true, out var item) ? item : null,
            _ when type == typeof(bool) => bool.TryParse(text.Trim(), out var flag) ? flag : null,
            _ when type == typeof(int) => int.TryParse(text, NumberStyles.Integer, invariant, out var number) ? number : null,
            _ when type == typeof(long) => long.TryParse(text, NumberStyles.Integer, invariant, out var number) ? number : null,
            _ when type == typeof(short) => short.TryParse(text, NumberStyles.Integer, invariant, out var number) ? number : null,
            _ when type == typeof(decimal) => decimal.TryParse(text, NumberStyles.Number, invariant, out var number) ? number : null,
            _ when type == typeof(double) => double.TryParse(text, NumberStyles.Float, invariant, out var number) ? number : null,
            _ when type == typeof(Guid) => Guid.TryParse(text, out var id) ? id : null,
            _ when type == typeof(DateOnly) => DateOnly.TryParseExact(text.Trim(), GridLabels.DateFormat, invariant, DateTimeStyles.None, out var date) ? date : null,
            _ when type == typeof(DateTime) => DateOnly.TryParseExact(text.Trim(), GridLabels.DateFormat, invariant, DateTimeStyles.None, out var day)
                ? DateTime.SpecifyKind(day.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc)
                : null,
            _ => throw new GridQueryException(field.Name, $"'{field.Name}' cannot be filtered."),
        };

        return value ?? throw new GridQueryException(field.Name, $"'{text}' is not a valid value for '{field.Name}'.");
    }

    /// <summary>Holds a filter value so EF Core sends it as a SQL parameter.</summary>
    internal sealed class ValueHolder<T>
    {
        public T Value { get; set; } = default!;
    }

    private sealed class ParameterReplacer(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }
}
