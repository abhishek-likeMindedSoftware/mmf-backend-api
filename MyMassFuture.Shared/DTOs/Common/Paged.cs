namespace MyMassFuture.Shared.DTOs.Common;

/// <summary>A page of a list: <c>{ items, page, pageSize, totalCount }</c> (portal plan section 8.1).</summary>
public class Paged<T>
{
    public IReadOnlyList<T> Items { get; init; } = [];
    public int Page { get; init; }
    public int PageSize { get; init; }
    public int TotalCount { get; init; }
}

/// <summary>A console grid page with optional group counts (console plan section 8.1).</summary>
public sealed class GridResult<T> : Paged<T>
{
    public IReadOnlyList<GridGroupDto>? Groups { get; init; }
}

public sealed record GridGroupDto(string Value, string Label, int Count);

/// <summary>The <c>data</c> of a 400 VALIDATION_FAILED response: <c>{ errors: { field: [messages] } }</c>.</summary>
public sealed record ValidationErrorsDto(IReadOnlyDictionary<string, string[]> Errors);
