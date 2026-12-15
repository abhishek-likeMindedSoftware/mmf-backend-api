using System.Linq.Expressions;

namespace MyMassFuture.Application.Services.Grid;

/// <summary>
/// A console grid, as <c>GridSourceBase&lt;TRow&gt;</c> in axcces-manager: its name, row key, declared fields, quick
/// search columns and default sort. <typeparamref name="TSource"/> is the flat query row the engine filters, sorts and
/// pages in SQL; <typeparamref name="TRow"/> is the DTO sent to the console, built from the page's source rows.
/// </summary>
public sealed class GridDefinition<TSource, TRow>
{
    private readonly Dictionary<string, GridField<TSource>> _fields = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<GridField<TSource>> _ordered = [];
    private readonly List<Expression<Func<TSource, string?>>> _search = [];
    private readonly List<Expression<Func<TSource, IEnumerable<string>>>> _searchLists = [];
    private readonly List<(string Field, bool Descending)> _defaultSort = [];
    private readonly Lazy<Func<TSource, Guid>> _readKey;

    public GridDefinition(string name, Expression<Func<TSource, Guid>> key, Func<TSource, TRow> map)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        Key = key;
        Map = map;
        _readKey = new Lazy<Func<TSource, Guid>>(key.Compile);
    }

    /// <summary>The grid's name in its route, export file name and audit row (<c>students</c>).</summary>
    public string Name { get; }

    /// <summary>The row key: always the last sort level, and the first step of the two-step page read.</summary>
    public Expression<Func<TSource, Guid>> Key { get; }

    public Func<TSource, TRow> Map { get; }

    /// <summary>The key of a materialized row.</summary>
    public Func<TSource, Guid> ReadKey => _readKey.Value;

    /// <summary>The fields in declared order (the default export columns).</summary>
    public IReadOnlyList<GridField<TSource>> Fields => _ordered;

    public IReadOnlyList<Expression<Func<TSource, string?>>> SearchFields => _search;

    /// <summary>List columns that <c>q</c> searches: a row matches when any item contains the term.</summary>
    public IReadOnlyList<Expression<Func<TSource, IEnumerable<string>>>> SearchLists => _searchLists;

    public IReadOnlyList<(string Field, bool Descending)> DefaultSort => _defaultSort;

    public GridDefinition<TSource, TRow> Field<TValue>(
        string name, string displayName, Expression<Func<TSource, TValue>> selector, GridFieldUse use = GridFieldUse.All)
    {
        return Add(new GridField<TSource>(name, displayName, selector, use));
    }

    /// <summary>
    /// A list of strings (a user's role keys): <c>eq</c> and <c>in</c> match a row holding any of the values, <c>ne</c>
    /// one holding none, <c>isnull</c> an empty list; <c>/values</c> counts each item. Not sortable or groupable.
    /// </summary>
    public GridDefinition<TSource, TRow> ListField(
        string name, string displayName, Expression<Func<TSource, IEnumerable<string>>> selector, Func<string, string>? itemLabel = null) =>
        Add(new GridField<TSource>(name, displayName, selector, itemLabel));

    private GridDefinition<TSource, TRow> Add(GridField<TSource> field)
    {
        if (!_fields.TryAdd(field.Name, field))
        {
            throw new InvalidOperationException($"Grid '{Name}' declares the field '{field.Name}' twice.");
        }

        _ordered.Add(field);
        return this;
    }

    /// <summary>Text columns that <c>q</c> searches (case-insensitive contains).</summary>
    public GridDefinition<TSource, TRow> Search(params Expression<Func<TSource, string?>>[] columns)
    {
        _search.AddRange(columns);
        return this;
    }

    /// <summary>List columns that <c>q</c> searches (any item contains the term, case-insensitive).</summary>
    public GridDefinition<TSource, TRow> SearchList(params Expression<Func<TSource, IEnumerable<string>>>[] columns)
    {
        _searchLists.AddRange(columns);
        return this;
    }

    public GridDefinition<TSource, TRow> SortBy(string field, bool descending = false)
    {
        if (!_fields.ContainsKey(field))
        {
            throw new InvalidOperationException($"Grid '{Name}' sorts by the undeclared field '{field}'.");
        }

        _defaultSort.Add((field, descending));
        return this;
    }

    public GridField<TSource>? Find(string? name) =>
        name is not null && _fields.TryGetValue(name.Trim(), out var field) ? field : null;
}
