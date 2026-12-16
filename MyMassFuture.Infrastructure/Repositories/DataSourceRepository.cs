using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.DataSources;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.DTOs.DataSources;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IDataSourceRepository"/>
public sealed class DataSourceRepository : IDataSourceRepository
{
    private readonly MyMassFutureDbContext _db;

    public DataSourceRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<DataSourceView>> ListAsync(CancellationToken cancellationToken) =>
        await Views(_db.DataSources.AsNoTracking().OrderBy(s => s.Name)).ToListAsync(cancellationToken);

    public Task<DataSourceView?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Views(_db.DataSources.AsNoTracking().Where(s => s.Id == id)).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<DataSourceRunView>> GetRunsAsync(Guid id, int max, CancellationToken cancellationToken) =>
        await RunViews(_db.DataSourceRuns.AsNoTracking().Where(r => r.DataSourceId == id).OrderByDescending(r => r.StartedAt).Take(max))
            .ToListAsync(cancellationToken);

    public Task<DataSourceRunView?> GetRunAsync(Guid runId, CancellationToken cancellationToken) =>
        RunViews(_db.DataSourceRuns.AsNoTracking().Where(r => r.Id == runId)).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<FieldMappingDto>> GetMappingsAsync(Guid id, CancellationToken cancellationToken) =>
        await _db.FieldMappings.AsNoTracking()
            .Where(m => m.DataSourceId == id)
            .OrderBy(m => m.SortOrder)
            .ThenBy(m => m.SourceField)
            .Select(m => new FieldMappingDto(m.Id, m.SourceField, m.TargetEntity, m.TargetField, m.Transform, m.IsRequired, m.SortOrder))
            .ToListAsync(cancellationToken);

    public Task<DataSource?> FindAsync(Guid id, bool withMappings, CancellationToken cancellationToken)
    {
        IQueryable<DataSource> sources = _db.DataSources;
        if (withMappings)
        {
            sources = sources.Include(s => s.FieldMappings);
        }

        return sources.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
    }

    public Task<DataSource?> FindOfferFileSourceAsync(CancellationToken cancellationToken) =>
        _db.DataSources
            .Where(s => s.Direction == DataDirection.Inbound && s.SourceType == SourceType.FileUpload)
            .OrderBy(s => s.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<bool> IsRunningAsync(Guid id, DateTime startedAfter, CancellationToken cancellationToken) =>
        _db.DataSourceRuns.AnyAsync(r => r.DataSourceId == id && r.EndedAt == null && r.StartedAt > startedAfter, cancellationToken);

    public void AddRun(DataSourceRun run) => _db.DataSourceRuns.Add(run);

    public void AddMapping(FieldMapping mapping) => _db.FieldMappings.Add(mapping);

    public void RemoveMapping(FieldMapping mapping) => _db.FieldMappings.Remove(mapping);

    private static IQueryable<DataSourceView> Views(IQueryable<DataSource> sources) =>
        sources.Select(s => new DataSourceView(
            s.Id, s.Name, s.Direction, s.SourceType, s.Schedule, s.IsActive, s.LastRunAt, s.LastRunStatus));

    /// <summary>Runs with the display name of the staff user who started them (deleted accounts included).</summary>
    private IQueryable<DataSourceRunView> RunViews(IQueryable<DataSourceRun> runs) =>
        runs.Select(r => new DataSourceRunView(
            r.Id, r.StartedAt, r.EndedAt, r.Status, r.RecordsRead, r.RecordsLoaded, r.RecordsFailed, r.Message,
            r.TriggeredByUserName == null ? null
                : _db.AppUsers.IgnoreQueryFilters().Where(u => u.UserName == r.TriggeredByUserName).Select(u => u.DisplayName).FirstOrDefault()
                  ?? r.TriggeredByUserName));
}
