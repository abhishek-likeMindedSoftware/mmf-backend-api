namespace MyMassFuture.Application.Services.Reports.Builder;

// The shapes a report builder query groups into. The key is a constructor call with named members (as an anonymous type is), so
// EF Core translates it to GROUP BY on SQL Server and SQLite; each aggregate keeps its natural type, so nothing is cast in SQL.

/// <summary>A group key of one to three values, read back in field order.</summary>
internal interface IReportKey
{
    object?[] Values { get; }
}

internal sealed class ReportKey<T1>(T1 k1) : IReportKey
{
    public T1 K1 { get; } = k1;

    public object?[] Values => [K1];
}

internal sealed class ReportKey<T1, T2>(T1 k1, T2 k2) : IReportKey
{
    public T1 K1 { get; } = k1;

    public T2 K2 { get; } = k2;

    public object?[] Values => [K1, K2];
}

internal sealed class ReportKey<T1, T2, T3>(T1 k1, T2 k2, T3 k3) : IReportKey
{
    public T1 K1 { get; } = k1;

    public T2 K2 { get; } = k2;

    public T3 K3 { get; } = k3;

    public object?[] Values => [K1, K2, K3];
}

/// <summary>One group as read from the database: its key, its row count and up to five aggregates.</summary>
internal interface IReportGroup
{
    object?[] KeyValues { get; }

    int Count { get; }

    object?[] Values { get; }
}

/// <summary>Unused value slots repeat the count, so every slot is a real aggregate.</summary>
internal sealed class ReportGroup<TKey, T0, T1, T2, T3, T4> : IReportGroup
    where TKey : IReportKey
{
    public TKey Key { get; init; } = default!;

    public int Count { get; init; }

    public T0 V0 { get; init; } = default!;

    public T1 V1 { get; init; } = default!;

    public T2 V2 { get; init; } = default!;

    public T3 V3 { get; init; } = default!;

    public T4 V4 { get; init; } = default!;

    public object?[] KeyValues => Key.Values;

    public object?[] Values => [V0, V1, V2, V3, V4];
}

/// <summary>Orders and compares group keys value by value: blanks last, then the values' own order.</summary>
internal sealed class ReportKeyComparer : IComparer<object?[]>, IEqualityComparer<object?[]>
{
    public static readonly ReportKeyComparer Instance = new();

    public int Compare(object?[]? x, object?[]? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return 1;
        if (y is null) return -1;
        for (var i = 0; i < Math.Min(x.Length, y.Length); i++)
        {
            var order = CompareValue(x[i], y[i]);
            if (order != 0) return order;
        }

        return x.Length.CompareTo(y.Length);
    }

    public bool Equals(object?[]? x, object?[]? y) => Compare(x, y) == 0;

    public int GetHashCode(object?[] obj)
    {
        var hash = new HashCode();
        foreach (var value in obj) hash.Add(value);
        return hash.ToHashCode();
    }

    private static int CompareValue(object? x, object? y) => (x, y) switch
    {
        (null, null) => 0,
        (null, _) => 1,
        (_, null) => -1,
        (string a, string b) => StringComparer.OrdinalIgnoreCase.Compare(a, b) is var text && text != 0 ? text : StringComparer.Ordinal.Compare(a, b),
        _ => Comparer<object>.Default.Compare(x, y),
    };
}
