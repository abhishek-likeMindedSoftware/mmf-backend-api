using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.DocumentTemplates;
using MyMassFuture.Application.Services.DocumentTemplates;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.DocumentTemplates;

namespace MyMassFuture.Api.Controllers;

/// <summary>
/// DOCX document templates (DHE_CONSOLE_PLAN.md section 8.3 "Document templates"). DHE staff read, download and preview;
/// Program Administrators upload drafts and publish.
/// </summary>
[Route("api/console/document-templates")]
[Authorize(Policy = PolicyConstants.Staff)]
public sealed class DocumentTemplatesController : ApiControllerBase
{
    /// <summary>The multipart limit: the file plus room for the form fields.</summary>
    private const long UploadRequestLimit = DocumentTemplateService.MaxBytes + 64 * 1024;

    private readonly IDocumentTemplateService _templates;

    public DocumentTemplatesController(IDocumentTemplateService templates)
    {
        _templates = templates;
    }

    [HttpGet]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<DocumentTemplateDto>>>> List(CancellationToken cancellationToken) =>
        FromResult(await _templates.GetTemplatesAsync(cancellationToken));

    [HttpGet("merge-fields")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MergeFieldsDto>>>> MergeFields(CancellationToken cancellationToken) =>
        FromResult(await _templates.GetMergeFieldsAsync(cancellationToken));

    /// <summary>Uploads a DOCX as the Draft of its code and language (multipart: <c>file</c>, <c>code</c>, <c>language</c>, <c>title</c>).</summary>
    [HttpPost]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    [RequestSizeLimit(UploadRequestLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = UploadRequestLimit)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<ApiResponse<DocumentTemplateDto>>> Upload(
        IFormFile? file, [FromForm] string? code, [FromForm] string? language, [FromForm] string? title, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return FromResult(ServiceResult<DocumentTemplateDto>.ValidationFailed(new Dictionary<string, string[]> { ["file"] = ["Choose a file."] }));
        }

        await using var content = file.OpenReadStream();
        var upload = new DocumentTemplateUpload(file.FileName, file.Length, code ?? string.Empty, language ?? string.Empty, title ?? string.Empty, content);
        return FromResult(await _templates.UploadAsync(upload, cancellationToken), HttpStatusCode.Created);
    }

    /// <summary>The stored DOCX.</summary>
    [HttpGet("{id:guid}/file")]
    [Authorize(Policy = PolicyConstants.Staff)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult> Download(Guid id, CancellationToken cancellationToken) =>
        FromFile(await _templates.GetFileAsync(id, cancellationToken));

    /// <summary>A short-lived SAS URL to download the stored DOCX.</summary>
    [HttpGet("{id:guid}/file-link")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<MyMassFuture.Shared.DTOs.Records.FileLinkDto>>> DownloadLink(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _templates.GetFileLinkAsync(id, cancellationToken));

    /// <summary>The template filled with Maya Santos's data, as a PDF.</summary>
    [HttpGet("{id:guid}/preview")]
    [Authorize(Policy = PolicyConstants.Staff)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult> Preview(Guid id, CancellationToken cancellationToken) =>
        FromFile(await _templates.GetPreviewAsync(id, cancellationToken));

    [HttpPost("{id:guid}/publish")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<DocumentTemplateDto>>> Publish(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _templates.PublishAsync(id, cancellationToken));
}
