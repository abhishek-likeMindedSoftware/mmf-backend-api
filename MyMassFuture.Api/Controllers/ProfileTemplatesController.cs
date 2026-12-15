using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Profiles;

namespace MyMassFuture.Api.Controllers;

/// <summary>Profile templates (DHE_CONSOLE_PLAN.md section 8.3). Institution users see their college's Published claim questions only.</summary>
[Route("api/console/profile-templates")]
[Authorize(Policy = PolicyConstants.ConsoleUser)]
public sealed class ProfileTemplatesController : ApiControllerBase
{
    private readonly IProfileTemplateService _templates;

    public ProfileTemplatesController(IProfileTemplateService templates)
    {
        _templates = templates;
    }

    /// <summary>The templates grid (DHE_CONSOLE_PLAN.md section 8.1 "Grid queries").</summary>
    [HttpGet]
    [Authorize(Policy = PolicyConstants.ConsoleUser)]
    public async Task<ActionResult<ApiResponse<GridResult<ProfileTemplateRowDto>>>> List([FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _templates.GetTemplatesAsync(query, cancellationToken));

    /// <summary>The distinct values of one column, for its filter checklist.</summary>
    [HttpGet("values")]
    [Authorize(Policy = PolicyConstants.ConsoleUser)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> Values([FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _templates.GetTemplateValuesAsync(query, cancellationToken));

    /// <summary>Every matching template version as CSV or XLSX (audited).</summary>
    [HttpGet("export")]
    [Authorize(Policy = PolicyConstants.ConsoleUser)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> Export([FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _templates.ExportTemplatesAsync(query, cancellationToken));

    [HttpGet("{id:guid}")]
    [Authorize(Policy = PolicyConstants.ConsoleUser)]
    public async Task<ActionResult<ApiResponse<ProfileTemplateDetailDto>>> Get(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _templates.GetTemplateAsync(id, cancellationToken));

    [HttpPost]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ProfileTemplateDetailDto>>> Create(SaveProfileTemplateRequest request, CancellationToken cancellationToken) =>
        FromResult(await _templates.CreateAsync(request, cancellationToken), HttpStatusCode.Created);

    [HttpPut("{id:guid}")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ProfileTemplateDetailDto>>> Update(Guid id, SaveProfileTemplateRequest request, CancellationToken cancellationToken) =>
        FromResult(await _templates.UpdateAsync(id, request, cancellationToken));

    [HttpPost("{id:guid}/new-version")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ProfileTemplateDetailDto>>> NewVersion(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _templates.NewVersionAsync(id, cancellationToken), HttpStatusCode.Created);

    [HttpPost("{id:guid}/validate")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ProfileTemplateProblemDto>>>> Validate(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _templates.ValidateAsync(id, cancellationToken));

    [HttpPost("{id:guid}/publish")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ProfileTemplateDetailDto>>> Publish(Guid id, ReasonRequest request, CancellationToken cancellationToken) =>
        FromResult(await _templates.PublishAsync(id, request, cancellationToken));

    [HttpPost("{id:guid}/retire")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ProfileTemplateDetailDto>>> Retire(Guid id, ReasonRequest request, CancellationToken cancellationToken) =>
        FromResult(await _templates.RetireAsync(id, request, cancellationToken));

    /// <summary>The audit trail of every version, its sections and questions (staff only).</summary>
    [HttpGet("{id:guid}/history")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AuditEntryDto>>>> History(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _templates.GetHistoryAsync(id, cancellationToken));

    /// <summary>The read-only form, empty or with a student's values (institution users: never with a student).</summary>
    [HttpGet("{id:guid}/preview")]
    [Authorize(Policy = PolicyConstants.ConsoleUser)]
    public async Task<ActionResult<ApiResponse<ProfileFormDto>>> Preview(
        Guid id, [FromQuery] Guid? studentId, [FromQuery] string? lang, CancellationToken cancellationToken) =>
        FromResult(await _templates.PreviewAsync(id, studentId, lang, cancellationToken));

    /// <summary>Validates the preview's values and computes Calculations, as on save; saves nothing (same scope as the preview).</summary>
    [HttpPost("{id:guid}/preview/check")]
    [Authorize(Policy = PolicyConstants.ConsoleUser)]
    public async Task<ActionResult<ApiResponse<PreviewCheckDto>>> PreviewCheck(Guid id, PreviewCheckRequest request, CancellationToken cancellationToken) =>
        FromResult(await _templates.PreviewCheckAsync(id, request, cancellationToken));
}
