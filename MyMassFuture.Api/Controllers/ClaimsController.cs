using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.DTOs.Profiles;

namespace MyMassFuture.Api.Controllers;

/// <summary>The student's claim (portal "claims" area): start, the five steps, review and discard. A student only ever reaches their own claim.</summary>
[Route("api/portal/claims")]
[Authorize(Policy = PolicyConstants.LinkedStudent)]
public sealed class ClaimsController : ApiControllerBase
{
    private readonly IClaimService _claims;
    private readonly IClaimCollegeFormService _collegeForm;

    public ClaimsController(IClaimService claims, IClaimCollegeFormService collegeForm)
    {
        _claims = claims;
        _collegeForm = collegeForm;
    }

    /// <summary>The Draft or active claim; <c>data</c> is null when there is none.</summary>
    [HttpGet("current")]
    public async Task<ActionResult<ApiResponse<ClaimDto?>>> Current(CancellationToken cancellationToken) =>
        FromResult(await _claims.GetCurrentAsync(cancellationToken));

    [HttpPost]
    public async Task<ActionResult<ApiResponse<ClaimDto>>> Start([FromBody] StartClaimRequest request, CancellationToken cancellationToken) =>
        FromResult(await _claims.StartAsync(request, cancellationToken));

    [HttpGet("{claimNumber}")]
    public async Task<ActionResult<ApiResponse<ClaimDto>>> Get(string claimNumber, CancellationToken cancellationToken) =>
        FromResult(await _claims.GetAsync(claimNumber, cancellationToken));

    [HttpPut("{claimNumber}/steps/1")]
    public async Task<ActionResult<ApiResponse<ClaimDto>>> SaveProfile(string claimNumber, [FromBody] SaveStep1Request request, CancellationToken cancellationToken) =>
        FromResult(await _claims.SaveProfileStepAsync(claimNumber, request, cancellationToken));

    [HttpPut("{claimNumber}/steps/2")]
    public async Task<ActionResult<ApiResponse<ClaimDto>>> SaveProgram(string claimNumber, [FromBody] SaveStep2Request request, CancellationToken cancellationToken) =>
        FromResult(await _claims.SaveProgramStepAsync(claimNumber, request, cancellationToken));

    [HttpPut("{claimNumber}/steps/3")]
    public async Task<ActionResult<ApiResponse<ClaimDto>>> SaveHousing(string claimNumber, [FromBody] SaveStep3Request request, CancellationToken cancellationToken) =>
        FromResult(await _claims.SaveHousingStepAsync(claimNumber, request, cancellationToken));

    [HttpPut("{claimNumber}/steps/4")]
    public async Task<ActionResult<ApiResponse<ClaimDto>>> SaveContact(string claimNumber, [FromBody] SaveStep4Request request, CancellationToken cancellationToken) =>
        FromResult(await _claims.SaveContactStepAsync(claimNumber, request, cancellationToken));

    [HttpPut("{claimNumber}/steps/5")]
    public async Task<ActionResult<ApiResponse<ClaimDto>>> SaveAgreements(string claimNumber, [FromBody] SaveStep5Request request, CancellationToken cancellationToken) =>
        FromResult(await _claims.SaveAgreementsStepAsync(claimNumber, request, cancellationToken));

    /// <summary>The college's own questions for this claim, from the form the claim started with.</summary>
    [HttpGet("{claimNumber}/form")]
    public async Task<ActionResult<ApiResponse<ProfileFormDto>>> CollegeForm(string claimNumber, [FromQuery] string? lang, CancellationToken cancellationToken) =>
        FromResult(await _collegeForm.GetAsync(claimNumber, lang, cancellationToken));

    /// <summary>What shows, what is required and which answers are wrong for the answers typed so far. Saves nothing.</summary>
    [HttpPost("{claimNumber}/form/evaluate")]
    public async Task<ActionResult<ApiResponse<ClaimFormEvaluationDto>>> EvaluateCollegeForm(string claimNumber, [FromBody] ClaimFormValuesRequest request, CancellationToken cancellationToken) =>
        FromResult(await _collegeForm.EvaluateAsync(claimNumber, request, cancellationToken));

    [HttpPut("{claimNumber}/form")]
    public async Task<ActionResult<ApiResponse<ClaimFormEvaluationDto>>> SaveCollegeForm(string claimNumber, [FromBody] ClaimFormValuesRequest request, CancellationToken cancellationToken) =>
        FromResult(await _collegeForm.SaveAsync(claimNumber, request, cancellationToken));

    [HttpGet("{claimNumber}/review")]
    public async Task<ActionResult<ApiResponse<ClaimReviewDto>>> Review(string claimNumber, CancellationToken cancellationToken) =>
        FromResult(await _claims.ReviewAsync(claimNumber, cancellationToken));

    /// <summary>Submits the claim. When something blocks, the error's <c>data</c> lists every blocker.</summary>
    [HttpPost("{claimNumber}/submit")]
    public async Task<ActionResult<ApiResponse<ClaimDto>>> Submit(string claimNumber, CancellationToken cancellationToken) =>
        FromResult(await _claims.SubmitAsync(claimNumber, cancellationToken));

    [HttpGet("{claimNumber}/confirmation")]
    public async Task<ActionResult<ApiResponse<ConfirmationDto>>> Confirmation(string claimNumber, CancellationToken cancellationToken) =>
        FromResult(await _claims.GetConfirmationAsync(claimNumber, cancellationToken));

    /// <summary>The confirmation email as it would be sent (nothing is sent).</summary>
    [HttpGet("{claimNumber}/email")]
    public async Task<ActionResult<ApiResponse<EmailPreviewDto>>> Email(string claimNumber, CancellationToken cancellationToken) =>
        FromResult(await _claims.GetEmailAsync(claimNumber, cancellationToken));

    [HttpGet("{claimNumber}/receipt")]
    public async Task<IActionResult> Receipt(string claimNumber, CancellationToken cancellationToken)
    {
        var result = await _claims.GetReceiptAsync(claimNumber, cancellationToken);
        return result.Success ? File(result.Data!.Content, result.Data.ContentType, result.Data.FileName) : FromResult(result).Result!;
    }

    [HttpPost("{claimNumber}/withdraw")]
    public async Task<ActionResult<ApiResponse<ClaimDto>>> Withdraw(string claimNumber, [FromBody] WithdrawRequest request, CancellationToken cancellationToken) =>
        FromResult(await _claims.WithdrawAsync(claimNumber, request, cancellationToken));

    [HttpPost("{claimNumber}/change-selection")]
    public async Task<ActionResult<ApiResponse<ClaimDto>>> ChangeSelection(string claimNumber, [FromBody] ChangeSelectionRequest request, CancellationToken cancellationToken) =>
        FromResult(await _claims.ChangeSelectionAsync(claimNumber, request, cancellationToken));

    [HttpDelete("{claimNumber}")]
    public async Task<ActionResult<ApiResponse<object>>> Discard(string claimNumber, CancellationToken cancellationToken) =>
        FromResult(await _claims.DiscardAsync(claimNumber, cancellationToken));
}
