using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IReferenceDataRepository"/>
public sealed class ReferenceDataRepository : IReferenceDataRepository
{
    private readonly MyMassFutureDbContext _db;

    public ReferenceDataRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public IQueryable<T> Query<T>()
        where T : BaseEntity =>
        _db.Set<T>().AsNoTracking();

    public Task<T?> FindAsync<T>(Guid id, CancellationToken cancellationToken)
        where T : BaseEntity =>
        _db.Set<T>().FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public void Add<T>(T entity)
        where T : BaseEntity =>
        _db.Set<T>().Add(entity);
}
