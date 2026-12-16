using MyMassFuture.Application.Models.Audit;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>Reads the insert-only audit log (02-data-model.md, AuditLog).</summary>
public interface IAuditRepository
{
    /// <summary>The Audit Log grid source: every audit row, no tracking. The grid engine filters, sorts and pages it on the server.</summary>
    IQueryable<AuditGridSource> GridRows();
}
