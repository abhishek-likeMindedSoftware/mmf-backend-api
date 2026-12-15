using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Profiles;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>Profile templates in the console (DHE_CONSOLE_PLAN.md section 8.3, 03-business-rules.md section 2.1).</summary>
public interface IProfileTemplateService
{
    /// <summary>The templates grid (filter, search, sort, page and group) over the versions the caller may see.</summary>
    Task<ServiceResult<GridResult<ProfileTemplateRowDto>>> GetTemplatesAsync(GridQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetTemplateValuesAsync(GridValuesQuery query, CancellationToken cancellationToken);

    /// <summary>The templates grid as CSV or XLSX, audited as <c>Grid.Exported</c>.</summary>
    Task<ServiceResult<GridFile>> ExportTemplatesAsync(GridExportQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<ProfileTemplateDetailDto>> GetTemplateAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>A Draft version 1, blank or a copy of <c>copyFromId</c>'s sections.</summary>
    Task<ServiceResult<ProfileTemplateDetailDto>> CreateAsync(SaveProfileTemplateRequest request, CancellationToken cancellationToken);

    /// <summary>Changes a Draft's details and top-level sections.</summary>
    Task<ServiceResult<ProfileTemplateDetailDto>> UpdateAsync(Guid id, SaveProfileTemplateRequest request, CancellationToken cancellationToken);

    /// <summary>A Draft copy of the version's placements; one Draft per code.</summary>
    Task<ServiceResult<ProfileTemplateDetailDto>> NewVersionAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>What would stop the template publishing; empty when it can publish.</summary>
    Task<ServiceResult<IReadOnlyList<ProfileTemplateProblemDto>>> ValidateAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Publishes a valid Draft and retires the version Published for the same scope, in one transaction.</summary>
    Task<ServiceResult<ProfileTemplateDetailDto>> PublishAsync(Guid id, ReasonRequest request, CancellationToken cancellationToken);

    Task<ServiceResult<ProfileTemplateDetailDto>> RetireAsync(Guid id, ReasonRequest request, CancellationToken cancellationToken);

    /// <summary>Audit rows for every version of the code, its placements, sections and questions, newest first.</summary>
    Task<ServiceResult<IReadOnlyList<AuditEntryDto>>> GetHistoryAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The read-only form, empty or with a student's values, in a language (English when missing).</summary>
    Task<ServiceResult<ProfileFormDto>> PreviewAsync(Guid id, Guid? studentId, string? language, CancellationToken cancellationToken);

    /// <summary>
    /// Validates the preview's values as the API would on save, and computes the Calculations (profile-question-types.md
    /// section 7). Same scope as <see cref="PreviewAsync"/>. Saves nothing.
    /// </summary>
    Task<ServiceResult<PreviewCheckDto>> PreviewCheckAsync(Guid id, PreviewCheckRequest request, CancellationToken cancellationToken);
}
