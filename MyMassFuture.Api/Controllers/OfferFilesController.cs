using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.OfferFiles;
using MyMassFuture.Application.Services.OfferFiles;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.OfferFiles;

namespace MyMassFuture.Api.Controllers;

/// <summary>Offer files (DHE_CONSOLE_PLAN.md section 8.3 "Offer files"). Program Administrators and Operations Analysts.</summary>
[Route("api/console")]
[Authorize(Policy = PolicyConstants.StaffOperator)]
public sealed class OfferFilesController : ApiControllerBase
{
    /// <summary>The multipart limit: the file plus room for the form fields.</summary>
    private const long UploadRequestLimit = OfferFileLayout.MaxBytes + 64 * 1024;

    private readonly IOfferFileService _files;

    public OfferFilesController(IOfferFileService files)
    {
        _files = files;
    }

    [HttpGet("offer-files")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<GridResult<OfferFileRowDto>>>> List([FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _files.GetFilesAsync(query, cancellationToken));

    [HttpGet("offer-files/values")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> Values([FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _files.GetFileValuesAsync(query, cancellationToken));

    [HttpGet("offer-files/export")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> Export([FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _files.ExportFilesAsync(query, cancellationToken));

    /// <summary>The blank upload template (CSV with the column headings and one example row).</summary>
    [HttpGet("offer-files/template")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public ActionResult Template() => FromFile(_files.GetTemplate());

    /// <summary>Uploads a new version for a term (multipart: <c>file</c>, <c>termCode</c>). The file stays Received until Validate.</summary>
    [HttpPost("offer-files")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    [RequestSizeLimit(UploadRequestLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = UploadRequestLimit)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<ApiResponse<OfferFileRowDto>>> Upload(IFormFile? file, [FromForm] string? termCode, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return FromResult(ServiceResult<OfferFileRowDto>.ValidationFailed(new Dictionary<string, string[]> { ["file"] = ["Choose a file."] }));
        }

        await using var content = file.OpenReadStream();
        var result = await _files.UploadAsync(new OfferFileUpload(file.FileName, file.Length, termCode ?? string.Empty, content), cancellationToken);
        return FromResult(result, HttpStatusCode.Created);
    }

    [HttpGet("offer-files/{id:guid}")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<OfferFileDetailDto>>> Get(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _files.GetFileAsync(id, cancellationToken));

    /// <summary>The file's rows. The Errors tab filters <c>status:in:Error|Duplicate</c>.</summary>
    [HttpGet("offer-files/{id:guid}/records")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<GridResult<OfferFileRecordDto>>>> Records(Guid id, [FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _files.GetRecordsAsync(id, query, cancellationToken));

    [HttpGet("offer-files/{id:guid}/records/values")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> RecordValues(Guid id, [FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _files.GetRecordValuesAsync(id, query, cancellationToken));

    [HttpGet("offer-files/{id:guid}/records/export")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> ExportRecords(Guid id, [FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _files.ExportRecordsAsync(id, query, cancellationToken));

    [HttpGet("offer-files/{id:guid}/offers")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<GridResult<ConsoleOfferRowDto>>>> Offers(Guid id, [FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _files.GetOffersAsync(id, query, cancellationToken));

    [HttpGet("offer-files/{id:guid}/offers/values")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> OfferValues(Guid id, [FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _files.GetOfferValuesAsync(id, query, cancellationToken));

    [HttpGet("offer-files/{id:guid}/offers/export")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> ExportOffers(Guid id, [FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _files.ExportOffersAsync(id, query, cancellationToken));

    [HttpGet("offer-files/{id:guid}/history")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AuditEntryDto>>>> History(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _files.GetHistoryAsync(id, cancellationToken));

    [HttpPost("offer-files/{id:guid}/validate")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<OfferFileDetailDto>>> Validate(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _files.ValidateAsync(id, cancellationToken));

    [HttpPost("offer-files/{id:guid}/reprocess")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<OfferFileDetailDto>>> Reprocess(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _files.ReprocessAsync(id, cancellationToken));

    [HttpGet("offer-files/{id:guid}/publish-preview")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<PublishPreviewDto>>> PublishPreview(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _files.GetPublishPreviewAsync(id, cancellationToken));

    [HttpPost("offer-files/{id:guid}/publish")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<OfferFileDetailDto>>> Publish(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _files.PublishAsync(id, cancellationToken));

    /// <summary>Fix: replaces a failed row's values and checks it again (Fixed, or the new errors).</summary>
    [HttpPut("offer-file-records/{id:guid}")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<OfferFileRecordDto>>> FixRecord(Guid id, [FromBody] FixRecordRequest request, CancellationToken cancellationToken) =>
        FromResult(await _files.FixRecordAsync(id, request, cancellationToken));
}
