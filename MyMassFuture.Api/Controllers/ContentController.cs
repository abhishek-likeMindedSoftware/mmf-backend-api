using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Content;
using MyMassFuture.Shared.DTOs.Grid;

namespace MyMassFuture.Api.Controllers;

/// <summary>
/// Content blocks, acknowledgments, consents and email templates (DHE_CONSOLE_PLAN.md section 8.3). <c>{type}</c> is
/// <c>blocks</c>, <c>acknowledgments</c>, <c>consents</c> or <c>email-templates</c>. DHE staff read and preview;
/// Program Administrators change drafts, make versions, translate and publish.
/// </summary>
[Route("api/console/content")]
[Authorize(Policy = PolicyConstants.Staff)]
public sealed class ContentController : ApiControllerBase
{
    private readonly IContentService _content;

    public ContentController(IContentService content)
    {
        _content = content;
    }

    /// <summary>The versions grid of one type (DHE_CONSOLE_PLAN.md section 8.1 "Grid queries").</summary>
    [HttpGet("{type}")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<GridResult<ContentRowDto>>>> List(string type, [FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _content.GetPageAsync(type, query, cancellationToken));

    /// <summary>The distinct values of one column, for its filter checklist.</summary>
    [HttpGet("{type}/values")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> Values(
        string type, [FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _content.GetValuesAsync(type, query, cancellationToken));

    /// <summary>Every matching version as CSV or XLSX (audited).</summary>
    [HttpGet("{type}/export")]
    [Authorize(Policy = PolicyConstants.Staff)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> Export(string type, [FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _content.ExportAsync(type, query, cancellationToken));

    /// <summary>The system codes of a type (email templates), when each is sent and the languages it has, for New template.</summary>
    [HttpGet("{type}/codes")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ContentCodeDto>>>> Codes(string type, CancellationToken cancellationToken) =>
        FromResult(await _content.GetCodesAsync(type, cancellationToken));

    [HttpGet("{type}/{id:guid}")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<ContentDetailDto>>> Get(string type, Guid id, CancellationToken cancellationToken) =>
        FromResult(await _content.GetAsync(type, id, cancellationToken));

    [HttpPut("{type}/{id:guid}")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ContentDetailDto>>> Update(
        string type, Guid id, UpdateContentRequest request, CancellationToken cancellationToken) =>
        FromResult(await _content.UpdateAsync(type, id, request, cancellationToken));

    /// <summary>A new acknowledgment, or an email template for a system code in a new language, as a draft; students see it once it is published.</summary>
    [HttpPost("{type}")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ContentDetailDto>>> Create(
        string type, CreateContentRequest request, CancellationToken cancellationToken) =>
        FromResult(await _content.CreateAsync(type, request, cancellationToken), HttpStatusCode.Created);

    /// <summary>Takes the live version out of use, with no replacement.</summary>
    [HttpPost("{type}/{id:guid}/retire")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ContentDetailDto>>> Retire(string type, Guid id, CancellationToken cancellationToken) =>
        FromResult(await _content.RetireAsync(type, id, cancellationToken));

    [HttpPost("{type}/{id:guid}/new-version")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ContentDetailDto>>> NewVersion(string type, Guid id, CancellationToken cancellationToken) =>
        FromResult(await _content.NewVersionAsync(type, id, cancellationToken), HttpStatusCode.Created);

    [HttpPost("{type}/{id:guid}/publish")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ContentDetailDto>>> Publish(string type, Guid id, CancellationToken cancellationToken) =>
        FromResult(await _content.PublishAsync(type, id, cancellationToken));

    [HttpPost("{type}/{id:guid}/translate")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ContentDetailDto>>> Translate(
        string type, Guid id, TranslateContentRequest request, CancellationToken cancellationToken) =>
        FromResult(await _content.TranslateAsync(type, id, request, cancellationToken), HttpStatusCode.Created);

    /// <summary>Renders unsaved text with Maya's data; saves nothing.</summary>
    [HttpPost("preview")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<ContentPreviewDto>>> Preview(ContentPreviewRequest request, CancellationToken cancellationToken) =>
        FromResult(await _content.PreviewAsync(request, cancellationToken));
}
