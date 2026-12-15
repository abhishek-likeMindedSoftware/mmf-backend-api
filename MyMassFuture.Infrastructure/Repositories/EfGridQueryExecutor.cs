using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using MyMassFuture.Application.Interfaces.Repositories;

namespace MyMassFuture.Infrastructure.Repositories;

/// <summary>Runs grid queries with EF Core's async operators; an in-memory list (a <c>AsQueryable()</c>) runs synchronously.</summary>
public sealed class EfGridQueryExecutor : IGridQueryExecutor
{
    public async Task<List<T>> ToListAsync<T>(IQueryable<T> query, CancellationToken cancellationToken) =>
        query.Provider is IAsyncQueryProvider ? await query.ToListAsync(cancellationToken) : query.ToList();

    public async Task<int> CountAsync<T>(IQueryable<T> query, CancellationToken cancellationToken) =>
        query.Provider is IAsyncQueryProvider ? await query.CountAsync(cancellationToken) : query.Count();
}
