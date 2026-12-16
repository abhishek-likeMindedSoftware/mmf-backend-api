using System.Linq.Expressions;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Application.Services.Reference;

/// <summary>What a set needs while it checks and applies a save.</summary>
/// <param name="Data">Reads and writes.</param>
/// <param name="Query">Runs composed queries.</param>
/// <param name="SaveAsync">Saves the pending changes with the request's reason (for a set that must save in two steps).</param>
internal sealed record ReferenceSaveContext(
    IReferenceDataRepository Data,
    IGridQueryExecutor Query,
    Func<CancellationToken, Task> SaveAsync);

/// <summary>One reference data set as the service sees it: its grid, its rows and how a save is checked and applied.</summary>
internal interface IReferenceSet<TDto>
    where TDto : class
{
    /// <summary>The route segment and grid name (<c>institutions</c>).</summary>
    string Key { get; }

    /// <summary>Only administrators read it (the Rules sets); every DHE staff role reads the others.</summary>
    bool AdministratorsOnly { get; }

    GridDefinition<TDto, TDto> Grid { get; }

    IQueryable<TDto> Rows(IReferenceDataRepository data);

    /// <summary>
    /// Checks the item and applies it to a new entity (no <paramref name="id"/>) or the existing one; the caller saves.
    /// Returns the entity id, or the failure (NotFound, VALIDATION_FAILED, REFERENCE_DUPLICATE_CODE, REFERENCE_IN_USE).
    /// </summary>
    Task<ServiceResult<Guid>> SaveAsync(Guid? id, TDto item, ReferenceSaveContext context, CancellationToken cancellationToken);
}

/// <summary>The shared load, create and apply steps; a set supplies its projection, grid and rules.</summary>
internal abstract class ReferenceSet<TEntity, TDto> : IReferenceSet<TDto>
    where TEntity : BaseEntity, new()
    where TDto : class
{
    protected const string CodeFixedMessage = "The code cannot change once it is created. Add a new one instead.";

    public abstract string Key { get; }

    public virtual bool AdministratorsOnly => false;

    public abstract GridDefinition<TDto, TDto> Grid { get; }

    /// <summary>
    /// The entity as its DTO, in one SQL projection the grid composes on. <paramref name="data"/> gives a set that shows
    /// values from another table (a lookup value's list name, a list's value count) a correlated subquery.
    /// </summary>
    protected abstract Expression<Func<TEntity, TDto>> Projection(IReferenceDataRepository data);

    public IQueryable<TDto> Rows(IReferenceDataRepository data) => data.Query<TEntity>().Select(Projection(data));

    public async Task<ServiceResult<Guid>> SaveAsync(Guid? id, TDto item, ReferenceSaveContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        TEntity entity;
        if (id is { } existing)
        {
            var found = await context.Data.FindAsync<TEntity>(existing, cancellationToken);
            if (found is null)
            {
                return ServiceResult<Guid>.NotFound();
            }

            entity = found;
        }
        else
        {
            entity = new TEntity { Id = Guid.NewGuid() };
        }

        var failure = await ApplyAsync(entity, item, id is null, context, cancellationToken);
        if (failure is not null)
        {
            return ServiceResult<Guid>.FailedFrom(failure);
        }

        if (id is null)
        {
            context.Data.Add(entity);
        }

        return ServiceResult<Guid>.Ok(entity.Id);
    }

    /// <summary>Checks the item against the other rows and copies it onto the entity; null when it applied.</summary>
    protected abstract Task<ServiceResult?> ApplyAsync(
        TEntity entity, TDto item, bool isNew, ReferenceSaveContext context, CancellationToken cancellationToken);

    protected static ServiceResult Field(string field, string message) =>
        ServiceResult.ValidationFailed(new Dictionary<string, string[]> { [field] = [message] });

    protected static ServiceResult Duplicate(string message) => ServiceResult.Conflict(ReferenceErrorCodes.DuplicateCode, message);

    protected static ServiceResult InUse(string message) => ServiceResult.Conflict(ReferenceErrorCodes.InUse, message);

    /// <summary>Whether another row (not <paramref name="self"/>) matches.</summary>
    protected static async Task<bool> TakenAsync(
        ReferenceSaveContext context, Guid self, Expression<Func<TEntity, bool>> match, CancellationToken cancellationToken) =>
        await context.Query.CountAsync(context.Data.Query<TEntity>().Where(match).Where(e => e.Id != self), cancellationToken) > 0;

    /// <summary>The id of the row of <typeparamref name="TOther"/> that matches, or null.</summary>
    protected static async Task<Guid?> FindIdAsync<TOther>(
        ReferenceSaveContext context, Expression<Func<TOther, bool>> match, CancellationToken cancellationToken)
        where TOther : BaseEntity =>
        (await context.Query.ToListAsync(context.Data.Query<TOther>().Where(match).Select(e => (Guid?)e.Id).Take(1), cancellationToken))
            .FirstOrDefault();

    protected static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>A time from the API as UTC (an unspecified kind is read as UTC, as every API time is).</summary>
    protected static DateTime Utc(DateTime value) =>
        value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value.ToUniversalTime();
}
