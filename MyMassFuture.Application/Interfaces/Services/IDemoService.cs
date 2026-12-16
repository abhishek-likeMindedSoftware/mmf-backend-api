using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Demo;
using MyMassFuture.Shared.DTOs.Grid;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// The Demo menu (DHE_CONSOLE_PLAN.md section 8.3, "Demo only"): the outbox of captured emails and texts (Program Administrators
/// and Operations Analysts) and Reset demo (Program Administrators). Everything is not found unless demo features are on.
/// </summary>
public interface IDemoService
{
    Task<ServiceResult<GridResult<OutboxItemDto>>> GetOutboxPageAsync(GridQuery query, CancellationToken cancellationToken);
    Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetOutboxValuesAsync(GridValuesQuery query, CancellationToken cancellationToken);
    Task<ServiceResult<GridFile>> ExportOutboxAsync(GridExportQuery query, CancellationToken cancellationToken);
    Task<ServiceResult<OutboxItemDto>> GetOutboxItemAsync(Guid id, CancellationToken cancellationToken);
    Task<ServiceResult<ResetDemoResultDto>> ResetAsync(ResetDemoRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// Puts the demo personas back to where the demo script starts (06-seed-data.md, "The demo script"), in one transaction and with
/// soft deletes only. Implemented next to the seed, which owns the demo data.
/// </summary>
public interface IDemoResetter
{
    /// <summary>Resets the demo; returns one plain sentence for each thing it put back.</summary>
    Task<IReadOnlyList<string>> ResetAsync(bool mayaClaimed, CancellationToken cancellationToken);
}
