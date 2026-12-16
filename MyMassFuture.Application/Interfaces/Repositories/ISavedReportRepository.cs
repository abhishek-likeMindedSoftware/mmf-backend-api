using MyMassFuture.Application.Models.Reports;
using MyMassFuture.Core.Entities;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>Saved report builder definitions. "Visible" means owned by the user or shared with one of their roles.</summary>
public interface ISavedReportRepository
{
    /// <summary>The visible saved reports, by name.</summary>
    Task<IReadOnlyList<SavedReportView>> ListVisibleAsync(Guid userId, IReadOnlyCollection<string> roles, CancellationToken cancellationToken);

    Task<SavedReportView?> GetVisibleAsync(Guid id, Guid userId, IReadOnlyCollection<string> roles, CancellationToken cancellationToken);

    /// <summary>The saved report to change (tracked).</summary>
    Task<SavedReport?> FindAsync(Guid id, CancellationToken cancellationToken);

    void Add(SavedReport report);

    /// <summary>Soft delete (the DbContext saves a remove as IsDeleted).</summary>
    void Remove(SavedReport report);
}
