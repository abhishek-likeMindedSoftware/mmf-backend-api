using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MyMassFuture.Api.Extensions;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Public;

namespace MyMassFuture.Api.Controllers;

/// <summary>Signed-out pages and page text (STUDENT_GUARDIAN_PORTAL_PLAN.md section 8 "Public and content"). No sign-in.</summary>
[Route("api")]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.Public)]
public sealed class PublicController : ApiControllerBase
{
    private readonly IPublicService _public;

    public PublicController(IPublicService publicService)
    {
        _public = publicService;
    }

    [HttpGet("public/landing")]
    public async Task<ActionResult<ApiResponse<LandingDto>>> Landing([FromQuery] string? lang, CancellationToken cancellationToken) =>
        FromResult(await _public.GetLandingAsync(lang, cancellationToken));

    [HttpGet("public/support")]
    public async Task<ActionResult<ApiResponse<SupportDto>>> Support(CancellationToken cancellationToken) =>
        FromResult(await _public.GetSupportAsync(cancellationToken));

    [HttpGet("content/{key}")]
    public async Task<ActionResult<ApiResponse<ContentBlockDto>>> Content(string key, [FromQuery] string? lang, CancellationToken cancellationToken) =>
        FromResult(await _public.GetContentAsync(key, lang, cancellationToken));
}
