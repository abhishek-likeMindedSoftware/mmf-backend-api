using System.Linq.Expressions;

namespace MyMassFuture.Application.Services.Grid;

/// <summary>What a grid field may be used for (DHE_CONSOLE_PLAN.md section 8.1 "Which fields").</summary>
[Flags]
public enum GridFieldUse
{
    None = 0,
    Sort = 1,
    Filter = 2,
    Group = 4,
    Export = 8,
    All = Sort | Filter | Group | Export,
}

/// <summary>One declared grid field: its query name (camelCase, dotted for nested values), export header and value.</summary>
public sealed class GridField<TSource>
{
    private readonly Lazy<Func<TSource, object?>> _read;

    internal GridField(string name, string displayName, LambdaExpression selector, GridFieldUse use)
    {
        Name = name;
        DisplayName = displayName;
        Selector = selector;
        Use = use;
        ValueType = selector.ReturnType;
        CoreType = Nullable.GetUnderlyingType(ValueType) ?? ValueType;
        _read = new Lazy<Func<TSource, object?>>(() =>
            Expression.Lambda<Func<TSource, object?>>(Expression.Convert(selector.Body, typeof(object)), selector.Parameters).Compile());
    }

    /// <summary>A list field (a user's roles): filtered by "any item matches", never sorted or grouped.</summary>
    internal GridField(string name, string displayName, Expression<Func<TSource, IEnumerable<string>>> selector, Func<string, string>? itemLabel)
    {
        Name = name;
        DisplayName = displayName;
        Selector = selector;
        Use = GridFieldUse.Filter | GridFieldUse.Export;
        ValueType = typeof(IEnumerable<string>);
        CoreType = typeof(string);
        IsList = true;
        ItemLabel = itemLabel ?? (item => item);
        var items = selector.Compile();
        _read = new Lazy<Func<TSource, object?>>(() => row => string.Join(", ", items(row).Select(ItemLabel).Order(StringComparer.OrdinalIgnoreCase)));
    }

    public string Name { get; }

    public string DisplayName { get; }

    /// <summary>The value over the grid's source row, translated to SQL.</summary>
    public LambdaExpression Selector { get; }

    public GridFieldUse Use { get; }

    public Type ValueType { get; }

    /// <summary>The value type without <see cref="Nullable{T}"/>; the item type (string) of a list field.</summary>
    public Type CoreType { get; }

    /// <summary>True for a list of strings, such as a user's role keys.</summary>
    public bool IsList { get; }

    /// <summary>The display text of a list item, for values and exports (a role key becomes "Program Administrator").</summary>
    public Func<string, string> ItemLabel { get; } = item => item;

    /// <summary>True when the value can be null (reference types and <see cref="Nullable{T}"/>). A list is empty, never null.</summary>
    public bool CanBeNull => !IsList && (!ValueType.IsValueType || Nullable.GetUnderlyingType(ValueType) is not null);

    public bool Can(GridFieldUse use) => (Use & use) == use;

    /// <summary>Reads the value from a materialized row, for exports; a list as its item labels joined with commas.</summary>
    public object? Read(TSource row) => _read.Value(row);
}
