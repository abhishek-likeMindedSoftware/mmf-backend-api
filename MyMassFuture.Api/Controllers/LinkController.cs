using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Linking;

namespace MyMassFuture.Api.Controllers;

/// <summary>
/// Portal record linking (STUDENT_GUARDIAN_PORTAL_PLAN.md section 8 "Linking"). A student account with no linked record
/// (StudentAccount policy); the summary is for the linked student.
/// </summary>
[Route("api/portal/link")]
[Authorize(Policy = PolicyConstants.StudentAccount)]
public sealed class LinkController : ApiControllerBase
{
    private readonly ILinkingService _linking;

    public LinkController(ILinkingService linking)
    {
        _linking = linking;
    }

    [HttpPost("find")]
    [Authorize(Policy = PolicyConstants.StudentAccount)]
    public async Task<ActionResult<ApiResponse<FindRecordResponse>>> Find([FromBody] FindRecordRequest request, CancellationToken cancellationToken) =>
        FromResult(await _linking.FindRecordAsync(request, cancellationToken));

    [HttpPost("questions")]
    [Authorize(Policy = PolicyConstants.StudentAccount)]
    public async Task<ActionResult<ApiResponse<IdentityQuestionSetDto>>> Questions(CancellationToken cancellationToken) =>
        FromResult(await _linking.GetQuestionsAsync(cancellationToken));

    /// <summary>On Passed, the portal calls the refresh endpoint to get an access token with <c>student_id</c>.</summary>
    [HttpPost("verify")]
    [Authorize(Policy = PolicyConstants.StudentAccount)]
    public async Task<ActionResult<ApiResponse<VerifyIdentityResponse>>> Verify([FromBody] VerifyIdentityRequest request, CancellationToken cancellationToken) =>
        FromResult(await _linking.VerifyAsync(request, cancellationToken));

    [HttpGet("summary")]
    [Authorize(Policy = PolicyConstants.LinkedStudent)]
    public async Task<ActionResult<ApiResponse<LinkSummaryDto>>> Summary(CancellationToken cancellationToken) =>
        FromResult(await _linking.GetSummaryAsync(cancellationToken));
}
