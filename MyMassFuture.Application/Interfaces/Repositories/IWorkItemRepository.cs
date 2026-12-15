using MyMassFuture.Application.Models.WorkItems;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>Work queue items (DHE_CONSOLE_PLAN.md section 8.3, Work queue).</summary>
public interface IWorkItemRepository
{
    /// <summary>The Work queue grid source (no tracking), with overdue worked out for <paramref name="today"/>.</summary>
    IQueryable<WorkItemGridSource> GridRows(DateOnly today);

    /// <summary>Open items: in all, by type, assigned to <paramref name="userId"/> and overdue on <paramref name="today"/>.</summary>
    Task<WorkItemCountsView> GetOpenCountsAsync(Guid? userId, DateOnly today, CancellationToken cancellationToken);

    /// <summary>The item, tracked; null when unknown.</summary>
    Task<WorkQueueItem?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The items with these ids, tracked.</summary>
    Task<IReadOnlyList<WorkQueueItem>> FindManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>
    /// The next item number, <c>WQ-</c> and the next value of the SQL Server sequence <c>WorkItemNumbers</c> (other providers:
    /// one more than the highest number so far).
    /// </summary>
    Task<string> NextNumberAsync(CancellationToken cancellationToken);

    /// <summary>True when an open item of <paramref name="type"/> points at one of <paramref name="relatedIds"/>.</summary>
    Task<bool> HasOpenItemAsync(WorkItemType type, string relatedEntityName, IReadOnlyCollection<Guid> relatedIds, CancellationToken cancellationToken);

    /// <summary>True when the student has an open item of <paramref name="type"/>.</summary>
    Task<bool> HasOpenItemForStudentAsync(WorkItemType type, Guid studentId, CancellationToken cancellationToken);

    /// <summary>The audit entries of the item, newest first.</summary>
    Task<IReadOnlyList<AuditEntryDto>> GetHistoryAsync(Guid id, int max, CancellationToken cancellationToken);

    void Add(WorkQueueItem item);
}
