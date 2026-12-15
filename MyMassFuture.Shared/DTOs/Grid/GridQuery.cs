namespace MyMassFuture.Shared.DTOs.Grid;

/// <summary>
/// The query string of every console grid endpoint (DHE_CONSOLE_PLAN.md section 8.1 "Grid queries"):
/// <c>page</c>, <c>pageSize</c>, <c>sort=field:asc,field2:desc</c>, <c>q</c>, repeatable <c>filter=field:op:value</c> and <c>groupBy</c>.
/// </summary>
public class GridQuery
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 200;

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = DefaultPageSize;

    public string? Sort { get; set; }

    public string? Q { get; set; }

    public string[]? Filter { get; set; }

    public string? GroupBy { get; set; }
}

/// <summary><c>GET /console/{grid}/values?field=...</c>: the distinct values of one column under the current query.</summary>
public sealed class GridValuesQuery : GridQuery
{
    public string? Field { get; set; }
}

/// <summary><c>GET /console/{grid}/export?format=csv|xlsx&amp;columns=a,b</c> plus the current query.</summary>
public sealed class GridExportQuery : GridQuery
{
    public string? Format { get; set; }

    public string? Columns { get; set; }
}

/// <summary>One choice in a column filter checklist.</summary>
public sealed record ColumnValueDto(string Value, string Label, int Count);
