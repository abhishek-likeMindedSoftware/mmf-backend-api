using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.ClaimForms;
using MyMassFuture.Shared.DTOs.Common;

namespace MyMassFuture.Api.Controllers;

/// <summary>
/// "Our claim questions" (console): the questions a college asks when a student claims a spot. DHE and the college edit the same form;
/// the service lets an Institution User reach only their own college (another college is a 404) and audits every change.
/// </summary>
[Route("api/console/claim-forms")]
[Authorize(Policy = PolicyConstants.ConsoleUser)]
public sealed class ClaimFormsController : ApiControllerBase
{
    private readonly IClaimFormService _forms;

    public ClaimFormsController(IClaimFormService forms)
    {
        _forms = forms;
    }

    /// <summary>The colleges the caller may open: all of them for DHE, only their own for an Institution User.</summary>
    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ClaimFormSummaryDto>>>> List(CancellationToken cancellationToken) =>
        FromResult(await _forms.ListAsync(cancellationToken));

    [HttpGet("{institutionId:guid}")]
    public async Task<ActionResult<ApiResponse<ClaimFormDto>>> Get(Guid institutionId, CancellationToken cancellationToken) =>
        FromResult(await _forms.GetAsync(institutionId, cancellationToken));

    [HttpGet("{institutionId:guid}/history")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AuditEntryDto>>>> History(Guid institutionId, CancellationToken cancellationToken) =>
        FromResult(await _forms.GetHistoryAsync(institutionId, cancellationToken));

    [HttpPost("{institutionId:guid}/customize")]
    public async Task<ActionResult<ApiResponse<ClaimFormDto>>> Customize(Guid institutionId, CancellationToken cancellationToken) =>
        FromResult(await _forms.CustomizeAsync(institutionId, cancellationToken));

    [HttpPost("{institutionId:guid}/questions")]
    public async Task<ActionResult<ApiResponse<ClaimFormDto>>> Add(Guid institutionId, [FromBody] SaveClaimQuestionRequest request, CancellationToken cancellationToken) =>
        FromResult(await _forms.AddQuestionAsync(institutionId, request, cancellationToken));

    [HttpPut("{institutionId:guid}/questions/{questionId:guid}")]
    public async Task<ActionResult<ApiResponse<ClaimFormDto>>> Update(
        Guid institutionId, Guid questionId, [FromBody] SaveClaimQuestionRequest request, CancellationToken cancellationToken) =>
        FromResult(await _forms.UpdateQuestionAsync(institutionId, questionId, request, cancellationToken));

    [HttpPost("{institutionId:guid}/questions/{questionId:guid}/remove")]
    public async Task<ActionResult<ApiResponse<ClaimFormDto>>> Remove(
        Guid institutionId, Guid questionId, [FromBody] ClaimFormNoteRequest request, CancellationToken cancellationToken) =>
        FromResult(await _forms.RemoveQuestionAsync(institutionId, questionId, request, cancellationToken));

    [HttpPost("{institutionId:guid}/publish")]
    public async Task<ActionResult<ApiResponse<ClaimFormDto>>> Publish(
        Guid institutionId, [FromBody] ReasonRequest request, [FromQuery] int? baseVersion, CancellationToken cancellationToken) =>
        FromResult(await _forms.PublishAsync(institutionId, request, baseVersion, cancellationToken));

    [HttpPost("{institutionId:guid}/discard-draft")]
    public async Task<ActionResult<ApiResponse<ClaimFormDto>>> Discard(Guid institutionId, CancellationToken cancellationToken) =>
        FromResult(await _forms.DiscardDraftAsync(institutionId, cancellationToken));

    [HttpPost("{institutionId:guid}/reset")]
    public async Task<ActionResult<ApiResponse<ClaimFormDto>>> Reset(Guid institutionId, [FromBody] ReasonRequest request, CancellationToken cancellationToken) =>
        FromResult(await _forms.ResetToStandardAsync(institutionId, request, cancellationToken));
}
