namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>
/// Runs a grid query built in the Application layer: asynchronously against the database, or in memory for a list
/// the service has already built. Keeps EF Core out of the Application project.
/// </summary>
public interface IGridQueryExecutor
{
    Task<List<T>> ToListAsync<T>(IQueryable<T> query, CancellationToken cancellationToken);

    Task<int> CountAsync<T>(IQueryable<T> query, CancellationToken cancellationToken);
}
