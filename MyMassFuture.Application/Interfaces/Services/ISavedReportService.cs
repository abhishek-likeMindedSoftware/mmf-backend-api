using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Reports;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Saved report builder definitions (DHE_CONSOLE_PLAN.md section 8.3 "Report builder"). A console user sees their own and those
/// shared with one of their roles, on datasets they may use; only the owner changes or deletes one; only DHE staff share.
/// </summary>
public interface ISavedReportService
{
    Task<ServiceResult<IReadOnlyList<SavedReportDto>>> ListAsync(CancellationToken cancellationToken);

    Task<ServiceResult<SavedReportDto>> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<ServiceResult<SavedReportDto>> CreateAsync(SaveReportRequest request, CancellationToken cancellationToken);

    Task<ServiceResult<SavedReportDto>> UpdateAsync(Guid id, SaveReportRequest request, CancellationToken cancellationToken);

    Task<ServiceResult> DeleteAsync(Guid id, CancellationToken cancellationToken);
}
