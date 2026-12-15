namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>
/// Saves every change of the current unit of work in one transaction, with the audit rows (axcces-manager
/// <c>IUnitOfWork</c>). Repositories only add and load; services call this once per state change.
/// </summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Runs <paramref name="work"/> (which may save more than once, for example when a unique index needs one row changed
    /// before another) in one database transaction, retried as a whole on a transient failure.
    /// </summary>
    Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken);
}
