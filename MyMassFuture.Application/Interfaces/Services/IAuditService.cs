using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Security &gt; Audit Log (DHE_CONSOLE_PLAN.md section 8.3 "Users and audit"): every audit row as a server-side grid with
/// column values and export. Program and Super Administrators and Read-only staff only.
/// </summary>
public interface IAuditService
{
    Task<ServiceResult<GridResult<AuditEntryDto>>> GetPageAsync(GridQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync(GridValuesQuery query, CancellationToken cancellationToken);

    /// <summary>The matching rows as CSV or Excel; the export itself is audited (<c>Grid.Exported</c>).</summary>
    Task<ServiceResult<GridFile>> ExportAsync(GridExportQuery query, CancellationToken cancellationToken);
}
