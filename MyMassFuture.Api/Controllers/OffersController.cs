using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Offers;

namespace MyMassFuture.Api.Controllers;

/// <summary>
/// The student's offers, compare, explore and the cost planner (portal "offers" area). A student only ever sees their own offers.
/// </summary>
[Route("api/portal")]
[Authorize(Policy = PolicyConstants.LinkedStudent)]
public sealed class OffersController : ApiControllerBase
{
    private readonly IOfferService _offers;

    public OffersController(IOfferService offers)
    {
        _offers = offers;
    }

    [HttpGet("offers")]
    public async Task<ActionResult<ApiResponse<OfferListDto>>> List([FromQuery] OfferListQuery query, CancellationToken cancellationToken) =>
        FromResult(await _offers.ListAsync(query, cancellationToken));

    [HttpGet("offers/{slug}")]
    public async Task<ActionResult<ApiResponse<OfferDetailDto>>> Get(string slug, CancellationToken cancellationToken) =>
        FromResult(await _offers.GetAsync(slug, cancellationToken));

    [HttpPut("offers/{slug}/saved")]
    public async Task<ActionResult<ApiResponse<SavedOfferResponse>>> SetSaved(string slug, [FromBody] SaveOfferRequest request, CancellationToken cancellationToken) =>
        FromResult(await _offers.SetSavedAsync(slug, request.IsSaved, cancellationToken));

    [HttpPut("offers/{slug}/note")]
    public async Task<ActionResult<ApiResponse<NoteResponse>>> SetNote(string slug, [FromBody] NoteRequest request, CancellationToken cancellationToken) =>
        FromResult(await _offers.SetNoteAsync(slug, request.Note, cancellationToken));

    [HttpPost("offers/{slug}/questions")]
    public async Task<ActionResult<ApiResponse<AskQuestionResponse>>> Ask(string slug, [FromBody] AskQuestionRequest request, CancellationToken cancellationToken) =>
        FromResult(await _offers.AskAsync(slug, request, cancellationToken));

    /// <summary><c>o</c> is a comma list of up to three college slugs.</summary>
    [HttpGet("compare")]
    public async Task<ActionResult<ApiResponse<CompareDto>>> Compare([FromQuery] string? o, CancellationToken cancellationToken) =>
        FromResult(await _offers.CompareAsync(o, cancellationToken));

    [HttpGet("institutions")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<InstitutionMapItemDto>>>> Institutions([FromQuery] InstitutionListQuery query, CancellationToken cancellationToken) =>
        FromResult(await _offers.ListInstitutionsAsync(query, cancellationToken));

    [HttpGet("institutions/{slug}")]
    public async Task<ActionResult<ApiResponse<InstitutionProfileDto>>> Institution(string slug, CancellationToken cancellationToken) =>
        FromResult(await _offers.GetInstitutionAsync(slug, cancellationToken));

    [HttpGet("plans/{slug}")]
    public async Task<ActionResult<ApiResponse<PlanDto>>> GetPlan(string slug, CancellationToken cancellationToken) =>
        FromResult(await _offers.GetPlanAsync(slug, cancellationToken));

    [HttpPut("plans/{slug}")]
    public async Task<ActionResult<ApiResponse<PlanDto>>> SavePlan(string slug, [FromBody] PlanInputsDto inputs, CancellationToken cancellationToken) =>
        FromResult(await _offers.SavePlanAsync(slug, inputs, cancellationToken));
}
