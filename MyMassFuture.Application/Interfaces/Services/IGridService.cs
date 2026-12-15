using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// The grid engine (DHE_CONSOLE_PLAN.md section 8.1): filter, search, sort with the key last, two-step page read,
/// group counts, column values and export, all over the source query a grid service passes in (in SQL for EF Core).
/// Callers check scope first: the source must already hold only rows the caller may see.
/// </summary>
public interface IGridService
{
    Task<ServiceResult<GridResult<TRow>>> PageAsync<TSource, TRow>(
        GridDefinition<TSource, TRow> grid, IQueryable<TSource> source, GridQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> ValuesAsync<TSource, TRow>(
        GridDefinition<TSource, TRow> grid, IQueryable<TSource> source, GridValuesQuery query, CancellationToken cancellationToken);

    /// <summary>Every matching row (at most <see cref="GridService.ExportRowLimit"/>), audited as <c>Grid.Exported</c>.</summary>
    Task<ServiceResult<GridFile>> ExportAsync<TSource, TRow>(
        GridDefinition<TSource, TRow> grid, IQueryable<TSource> source, GridExportQuery query, CancellationToken cancellationToken);
}
