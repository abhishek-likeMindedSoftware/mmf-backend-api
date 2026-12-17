using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using MyMassFuture.Api.Extensions;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Auth;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.DTOs.Auth;

namespace MyMassFuture.Api.Controllers;

/// <summary>
/// One-click persona sign-in for Development and Demo (MASTER_PLAN.md section 5.2). The controller is only part of the
/// app when demo sign-in is on (<c>DemoControllerFeatureProvider</c>).
/// </summary>
[Route("api/auth/demo")]
public sealed class DemoAuthController : AuthControllerBase
{
    private readonly IDemoAuthService _demoAuthService;

    public DemoAuthController(IDemoAuthService demoAuthService, IOptions<AuthSettings> authOptions)
        : base(authOptions)
    {
        _demoAuthService = demoAuthService;
    }

    /// <summary>The persona buttons of an app: <c>portal</c> (default) or <c>console</c>.</summary>
    [HttpGet("personas")]
    [AllowAnonymous]
    public ActionResult<ApiResponse<IReadOnlyList<DemoPersonaDto>>> Personas([FromQuery] string? app) =>
        FromResult(_demoAuthService.GetPersonas(app));

    /// <summary>
    /// Signs in as a seeded persona. Returns <see cref="LoginResponse"/> for a portal persona and
    /// <see cref="ConsoleLoginResponse"/> for a console persona, with that app's refresh cookie.
    /// </summary>
    [HttpPost("{key}")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType(typeof(ApiResponse<LoginResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<ConsoleLoginResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SignIn(string key, CancellationToken cancellationToken)
    {
        var result = await _demoAuthService.SignInAsync(key, cancellationToken);
        if (!result.Success || result.Data is not { } signIn)
        {
            return Failure(result);
        }

        IConvertToActionResult response = signIn.Portal is { } portal
            ? PortalSession(ServiceResult<AuthSession<MeDto>>.Ok(portal, result.Message))
            : ConsoleSession(ServiceResult<AuthSession<ConsoleMeDto>>.Ok(signIn.Console!, result.Message));
        return response.Convert();
    }
}
