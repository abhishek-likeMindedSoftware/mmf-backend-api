using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using MyMassFuture.Api.Auth;
using MyMassFuture.Api.Extensions;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.DTOs.Family;

namespace MyMassFuture.Api.Controllers;

/// <summary>
/// The guardian's pages (E21, E22): no sign-in. <c>POST open</c> swaps the secure-link token for a short session cookie
/// (its own scheme, one student); the rest read that session and re-check the invitation on every request.
/// </summary>
[Route("api/family")]
public sealed class FamilyController : ApiControllerBase
{
    private readonly IFamilyService _family;
    private readonly JwtSettings _jwt;
    private readonly bool _crossSiteCookies;
    private readonly IClock _clock;

    public FamilyController(IFamilyService family, IOptions<JwtSettings> jwt, IOptions<AuthSettings> authOptions, IClock clock)
    {
        _family = family;
        _jwt = jwt.Value;
        _crossSiteCookies = authOptions.Value.CrossSiteCookies;
        _clock = clock;
    }

    /// <summary>The link's token for a session. Every bad link gets the same answer.</summary>
    [HttpPost("open")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<ActionResult<ApiResponse<FamilySessionDto>>> Open([FromBody] OpenFamilyLinkRequest request, CancellationToken cancellationToken)
    {
        var result = await _family.OpenAsync(request?.Token, cancellationToken);
        if (!result.Success) return FromResult(ServiceResult<FamilySessionDto>.NotFound(result.Message ?? string.Empty, ErrorCodes.FamilyLinkInvalid));

        var opened = result.Data!;
        FamilyAuth.SignIn(Response, _jwt, opened.AccessId, opened.GuardianId, opened.StudentId, opened.Session.GuardianName, _clock.UtcNow, _crossSiteCookies);
        return FromResult(ServiceResult<FamilySessionDto>.Ok(opened.Session));
    }

    [HttpPost("sign-out")]
    [AllowAnonymous]
    public ActionResult<ApiResponse<object>> EndSession()
    {
        FamilyAuth.SignOut(Response, _crossSiteCookies);
        return FromResult(ServiceResult.Ok());
    }

    [HttpGet("me")]
    [Authorize(Policy = PolicyConstants.FamilyGuest)]
    public async Task<ActionResult<ApiResponse<FamilySessionDto>>> Me(CancellationToken cancellationToken) =>
        FromResult(await _family.MeAsync(cancellationToken));

    [HttpGet("students")]
    [Authorize(Policy = PolicyConstants.FamilyGuest)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<FamilyStudentDto>>>> Students(CancellationToken cancellationToken) =>
        FromResult(await _family.StudentsAsync(cancellationToken));

    [HttpGet("students/{studentId:guid}")]
    [Authorize(Policy = PolicyConstants.FamilyGuest)]
    public async Task<ActionResult<ApiResponse<FamilyPlanDto>>> Plan(Guid studentId, CancellationToken cancellationToken) =>
        FromResult(await _family.PlanAsync(studentId, cancellationToken));

    [HttpGet("consents/{claimNumber}")]
    [Authorize(Policy = PolicyConstants.FamilyGuest)]
    public async Task<ActionResult<ApiResponse<FamilyConsentDto>>> Consent(string claimNumber, CancellationToken cancellationToken) =>
        FromResult(await _family.GetConsentAsync(claimNumber, cancellationToken));

    [HttpPost("consents/{claimNumber}")]
    [Authorize(Policy = PolicyConstants.FamilyGuest)]
    public async Task<ActionResult<ApiResponse<FamilyConsentDto>>> Grant(string claimNumber, [FromBody] GiveConsentRequest request, CancellationToken cancellationToken) =>
        FromResult(await _family.GrantAsync(claimNumber, request, Request.Headers.UserAgent.ToString(), cancellationToken));

    [HttpPost("consents/{claimNumber}/decline")]
    [Authorize(Policy = PolicyConstants.FamilyGuest)]
    public async Task<ActionResult<ApiResponse<FamilyConsentDto>>> Decline(string claimNumber, [FromBody] DeclineConsentRequest request, CancellationToken cancellationToken) =>
        FromResult(await _family.DeclineAsync(claimNumber, request, Request.Headers.UserAgent.ToString(), cancellationToken));
}
