using MyMassFuture.Core.Entities;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>
/// Reads and writes for the console reference data sets (ReferenceDataService). Queries are composed by the service and
/// run through <see cref="IGridQueryExecutor"/>, so EF Core stays out of the Application layer.
/// </summary>
public interface IReferenceDataRepository
{
    /// <summary>A no-tracking query over the entity (deleted rows hidden).</summary>
    IQueryable<T> Query<T>()
        where T : BaseEntity;

    /// <summary>The tracked entity, for a change; null when unknown.</summary>
    Task<T?> FindAsync<T>(Guid id, CancellationToken cancellationToken)
        where T : BaseEntity;

    void Add<T>(T entity)
        where T : BaseEntity;
}
