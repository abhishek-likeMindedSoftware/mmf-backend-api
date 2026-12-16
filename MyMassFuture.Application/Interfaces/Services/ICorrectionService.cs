using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Profile corrections in the console (DHE_CONSOLE_PLAN.md section 8.3, 03-business-rules.md section 2): the review grid and
/// approve or reject for Program Administrators and Operations Analysts, and the Student 360 Corrections tab for DHE staff.
/// Anyone else gets 404.
/// </summary>
public interface ICorrectionService
{
    Task<ServiceResult<GridResult<CorrectionDto>>> GetPageAsync(GridQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync(GridValuesQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<GridFile>> ExportAsync(GridExportQuery query, CancellationToken cancellationToken);

    /// <summary>The student's requests, newest first (Student 360 Corrections tab).</summary>
    Task<ServiceResult<IReadOnlyList<CorrectionDto>>> GetForStudentAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the requested value to the record, resolves the work item and tells the student, in one transaction; the
    /// resolution note is the audit reason. Offers never change because of a correction.
    /// </summary>
    Task<ServiceResult<CorrectionDto>> ApproveAsync(Guid id, ResolveCorrectionRequest request, CancellationToken cancellationToken);

    /// <summary>Leaves the record as it is, resolves the work item and tells the student with the note, in one transaction.</summary>
    Task<ServiceResult<CorrectionDto>> RejectAsync(Guid id, ResolveCorrectionRequest request, CancellationToken cancellationToken);
}
