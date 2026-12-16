using System.Globalization;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.WorkItems;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IWorkItemRepository"/>
public sealed class WorkItemRepository : IWorkItemRepository
{
    public const string NumberPrefix = "WQ-";
    private const int SasidSuffixLength = 4;

    // A constant (no user input); SqlQueryRaw needs the scalar column named Value.
    private const string NextNumberSql = "SELECT NEXT VALUE FOR [" + MyMassFutureDbContext.WorkItemNumberSequence + "] AS [Value]";

    private readonly MyMassFutureDbContext _db;

    public WorkItemRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public IQueryable<WorkItemGridSource> GridRows(DateOnly today) =>
        _db.WorkQueueItems.AsNoTracking().Select(w => new WorkItemGridSource
        {
            Id = w.Id,
            Number = w.Number,
            Type = w.Type,
            Priority = w.Priority,
            Status = w.Status,
            StudentId = w.StudentId,
            StudentFirstName = w.Student == null ? null : w.Student.FirstName,
            StudentLastName = w.Student == null ? null : w.Student.LastName,
            StudentPreferredName = w.Student == null ? null : w.Student.PreferredName,
            StudentName = w.Student == null ? null : w.Student.LastName + ", " + w.Student.FirstName,
            SasidLast4 = w.Student == null ? null
                : w.Student.Sasid.Length > SasidSuffixLength ? w.Student.Sasid.Substring(w.Student.Sasid.Length - SasidSuffixLength) : w.Student.Sasid,
            Summary = w.Summary,
            AssignedToId = w.AssignedToId,
            AssignedToName = w.AssignedTo == null ? null : w.AssignedTo.DisplayName,
            DueDate = w.DueDate,
            IsOverdue = w.Status != WorkItemStatus.Resolved && w.DueDate < today,
            CreatedAt = w.CreatedAt,
            ResolvedAt = w.ResolvedAt,
            RelatedEntityName = w.RelatedEntityName,
            RelatedEntityId = w.RelatedEntityId,
            ResolutionNote = w.ResolutionNote,
            ResolvedBy = w.ResolvedByUserName == null ? null
                : _db.AppUsers.IgnoreQueryFilters().Where(u => u.UserName == w.ResolvedByUserName).Select(u => u.DisplayName).FirstOrDefault()
                  ?? w.ResolvedByUserName,
        });

    public async Task<WorkItemCountsView> GetOpenCountsAsync(Guid? userId, DateOnly today, CancellationToken cancellationToken)
    {
        // One grouped query over the open items (index IX_WorkQueueItems_Status_Type_DueDate); the totals are summed in memory.
        var groups = await _db.WorkQueueItems.AsNoTracking()
            .Where(w => w.Status != WorkItemStatus.Resolved)
            .GroupBy(w => w.Type)
            .Select(g => new
            {
                Type = g.Key,
                Count = g.Count(),
                Mine = g.Count(w => userId != null && w.AssignedToId == userId),
                Overdue = g.Count(w => w.DueDate < today),
            })
            .ToListAsync(cancellationToken);

        var byType = Enum.GetValues<WorkItemType>().ToDictionary(t => t, t => groups.FirstOrDefault(g => g.Type == t)?.Count ?? 0);
        var overdueByType = Enum.GetValues<WorkItemType>().ToDictionary(t => t, t => groups.FirstOrDefault(g => g.Type == t)?.Overdue ?? 0);
        return new WorkItemCountsView(groups.Sum(g => g.Count), byType, groups.Sum(g => g.Mine), groups.Sum(g => g.Overdue), overdueByType);
    }

    public Task<WorkQueueItem?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        _db.WorkQueueItems.FirstOrDefaultAsync(w => w.Id == id, cancellationToken);

    public async Task<IReadOnlyList<WorkQueueItem>> FindManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await _db.WorkQueueItems.Where(w => ids.Contains(w.Id)).ToListAsync(cancellationToken);

    public async Task<string> NextNumberAsync(CancellationToken cancellationToken)
    {
        if (_db.Database.IsSqlServer())
        {
            // ToListAsync, not SingleAsync: SQL Server cannot wrap NEXT VALUE FOR in the sub-select SingleAsync adds.
            var next = (await _db.Database.SqlQueryRaw<int>(NextNumberSql).ToListAsync(cancellationToken)).Single();
            return Format(next);
        }

        // Other providers (SQLite in the service tests): one more than the highest number saved or waiting to be saved.
        var numbers = await _db.WorkQueueItems.IgnoreQueryFilters().Select(w => w.Number).ToListAsync(cancellationToken);
        numbers.AddRange(_db.ChangeTracker.Entries<WorkQueueItem>().Where(e => e.State == EntityState.Added).Select(e => e.Entity.Number));
        var highest = numbers.Select(Parse).DefaultIfEmpty(MyMassFutureDbContext.WorkItemNumberStart - 1).Max();
        return Format(highest + 1);
    }

    public Task<bool> HasOpenItemAsync(WorkItemType type, string relatedEntityName, IReadOnlyCollection<Guid> relatedIds, CancellationToken cancellationToken) =>
        _db.WorkQueueItems.AnyAsync(
            w => w.Type == type && w.Status != WorkItemStatus.Resolved && w.RelatedEntityName == relatedEntityName
                 && w.RelatedEntityId != null && relatedIds.Contains(w.RelatedEntityId.Value),
            cancellationToken);

    public Task<bool> HasOpenItemForStudentAsync(WorkItemType type, Guid studentId, CancellationToken cancellationToken) =>
        _db.WorkQueueItems.AnyAsync(w => w.Type == type && w.Status != WorkItemStatus.Resolved && w.StudentId == studentId, cancellationToken);

    public async Task<IReadOnlyList<AuditEntryDto>> GetHistoryAsync(Guid id, int max, CancellationToken cancellationToken) =>
        await _db.AuditLogs.AsNoTracking()
            .Where(a => a.EntityId == id)
            .OrderByDescending(a => a.OccurredAt)
            .ThenByDescending(a => a.Id)
            .Take(max)
            .Select(a => new AuditEntryDto(
                a.Id, a.OccurredAt, a.ActorType, a.ActorId, a.Action, a.EntityName, a.EntityId,
                a.FieldName, a.OldValue, a.NewValue, a.Reason, a.CorrelationId))
            .ToListAsync(cancellationToken);

    public void Add(WorkQueueItem item) => _db.WorkQueueItems.Add(item);

    public static string Format(int number) => NumberPrefix + number.ToString(CultureInfo.InvariantCulture);

    private static int Parse(string number) =>
        number.StartsWith(NumberPrefix, StringComparison.Ordinal)
        && int.TryParse(number.AsSpan(NumberPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : 0;
}
