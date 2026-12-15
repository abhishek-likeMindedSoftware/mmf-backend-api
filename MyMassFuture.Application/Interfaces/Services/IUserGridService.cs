using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Users;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>The console Users grid (DHE_CONSOLE_PLAN.md section 8.3): Program and Super Administrators only.</summary>
public interface IUserGridService
{
    Task<ServiceResult<GridResult<ConsoleUserDto>>> GetPageAsync(GridQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync(GridValuesQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<GridFile>> ExportAsync(GridExportQuery query, CancellationToken cancellationToken);
}
