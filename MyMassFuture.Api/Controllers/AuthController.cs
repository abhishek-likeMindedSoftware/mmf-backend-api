using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using MyMassFuture.Api.Auth;
using MyMassFuture.Api.Extensions;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.DTOs.Auth;
using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Api.Controllers;

/// <summary>Accounts and sessions for both apps (MASTER_PLAN.md section 5.5).</summary>
[Route("api/auth")]
public sealed class AuthController : AuthControllerBase
{
    private readonly IAuthService _authService;
    private readonly IAccountService _accountService;
    private readonly IInvitationService _invitations;
    private readonly IImpersonationService _impersonation;

    public AuthController(
        IAuthService authService, IAccountService accountService, IInvitationService invitations, IImpersonationService impersonation, IOptions<AuthSettings> authOptions)
        : base(authOptions)
    {
        _impersonation = impersonation;
        _invitations = invitations;
        _authService = authService;
        _accountService = accountService;
    }

    /// <summary>A student creates an account; a verification email follows.</summary>
    [HttpPost("portal/register")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<ActionResult<ApiResponse<RegisterResponse>>> RegisterStudent(RegisterRequest request, CancellationToken cancellationToken) =>
        FromResult(await _accountService.RegisterStudentAsync(request, cancellationToken), HttpStatusCode.Created);

    /// <summary>A guardian creates an account from an invite and is signed in.</summary>
    [HttpPost("family/register")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<ActionResult<ApiResponse<LoginResponse>>> RegisterGuardian(GuardianRegisterRequest request, CancellationToken cancellationToken) =>
        PortalSession(await _accountService.RegisterGuardianAsync(request, cancellationToken));

    /// <summary>Who a link invitation is for. A POST, so the token is not in a URL the server logs.</summary>
    [HttpPost("portal/invitations/preview")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<ActionResult<ApiResponse<InvitationPreviewDto>>> PreviewInvitation(InvitationTokenRequest request, CancellationToken cancellationToken) =>
        FromResult(await _invitations.PreviewAsync(request, cancellationToken));

    /// <summary>Creates the student's account from a link invitation and signs them in. The record is not linked yet.</summary>
    [HttpPost("portal/invitations/accept")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<ActionResult<ApiResponse<LoginResponse>>> AcceptInvitation(AcceptInvitationRequest request, CancellationToken cancellationToken) =>
        PortalSession(await _invitations.AcceptAsync(request, cancellationToken));

    [HttpPost("verify-email")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<ActionResult<ApiResponse<VerifyEmailResponse>>> VerifyEmail(VerifyEmailRequest request, CancellationToken cancellationToken) =>
        FromResult(await _accountService.VerifyEmailAsync(request, cancellationToken));

    /// <summary>Student or guardian sign-in. Sets the <c>mmf_rt_portal</c> cookie.</summary>
    [HttpPost("portal/login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<ActionResult<ApiResponse<LoginResponse>>> PortalLogin(LoginRequest request, CancellationToken cancellationToken) =>
        PortalSession(await _authService.SignInPortalAsync(request, cancellationToken));

    /// <summary>
    /// Starts a staff impersonation session from the single-use code the console handed over (anonymous: the code is
    /// the credential). Sets the <c>mmf_rt_portal</c> cookie; the session ends after <c>Jwt:ImpersonationMinutes</c>.
    /// </summary>
    [HttpPost("portal/impersonation")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<ActionResult<ApiResponse<LoginResponse>>> RedeemImpersonation(ImpersonationRedeemRequest request, CancellationToken cancellationToken) =>
        PortalSession(await _impersonation.RedeemAsync(request, cancellationToken));

    /// <summary>Staff or institution sign-in. Sets the <c>mmf_rt_console</c> cookie.</summary>
    [HttpPost("console/login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<ActionResult<ApiResponse<ConsoleLoginResponse>>> ConsoleLogin(LoginRequest request, CancellationToken cancellationToken) =>
        ConsoleSession(await _authService.SignInConsoleAsync(request, cancellationToken));

    /// <summary>
    /// A new token pair from the refresh cookie of the app in the body (portal when there is no body). The response
    /// body is <see cref="LoginResponse"/> for the portal and <see cref="ConsoleLoginResponse"/> for the console.
    /// </summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<LoginResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<ConsoleLoginResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Refresh(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] AppSessionRequest? request, CancellationToken cancellationToken)
    {
        var app = request?.App ?? AppNames.Portal;
        var refreshToken = RefreshCookies.Read(Request, app);

        IConvertToActionResult response = app == AppNames.Console
            ? ConsoleSession(await _authService.RefreshConsoleAsync(refreshToken, cancellationToken))
            : PortalSession(await _authService.RefreshPortalAsync(refreshToken, cancellationToken));

        var result = response.Convert();
        if (result is ObjectResult { StatusCode: StatusCodes.Status401Unauthorized })
        {
            RefreshCookies.Clear(Response, app, CrossSiteCookies);
        }

        return result;
    }

    /// <summary>Ends the session and clears the cookie of the app in the body (the token's app when there is no body).</summary>
    [HttpPost("logout")]
    [Authorize(Policy = PolicyConstants.SignedIn)]
    public async Task<ActionResult<ApiResponse<object>>> Logout(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] AppSessionRequest? request, CancellationToken cancellationToken)
    {
        var app = request?.App ?? User.FindFirst(MmfClaimTypes.App)?.Value ?? AppNames.Portal;
        var result = await _authService.SignOutAsync(RefreshCookies.Read(Request, app), cancellationToken);
        RefreshCookies.Clear(Response, app, CrossSiteCookies);
        return FromResult(result);
    }

    /// <summary>Always answers 200, so it does not reveal whether an account exists.</summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<ActionResult<ApiResponse<object>>> ForgotPassword(ForgotPasswordRequest request, CancellationToken cancellationToken) =>
        FromResult(await _accountService.ForgotPasswordAsync(request, cancellationToken));

    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<ActionResult<ApiResponse<object>>> ResetPassword(ResetPasswordRequest request, CancellationToken cancellationToken) =>
        FromResult(await _accountService.ResetPasswordAsync(request, cancellationToken));

    /// <summary>
    /// Changes the caller's password (required at a staff user's first sign-in). Returns <see cref="ConsoleMeDto"/> for a
    /// console token and <see cref="MeDto"/> for a portal token.
    /// </summary>
    [HttpPost("change-password")]
    [Authorize(Policy = PolicyConstants.SignedIn)]
    [ProducesResponseType(typeof(ApiResponse<ConsoleMeDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<MeDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<object>>> ChangePassword(ChangePasswordRequest request, CancellationToken cancellationToken) =>
        FromResult(await _accountService.ChangePasswordAsync(request, cancellationToken));

    /// <summary>Who is signed in to the portal; also answers for a staff preview token.</summary>
    [HttpGet("me")]
    [Authorize(Policy = PolicyConstants.PortalUser)]
    public async Task<ActionResult<ApiResponse<MeDto>>> Me(CancellationToken cancellationToken) =>
        FromResult(await _authService.GetPortalMeAsync(cancellationToken));

    [HttpGet("console/me")]
    [Authorize(Policy = PolicyConstants.ConsoleUser)]
    public async Task<ActionResult<ApiResponse<ConsoleMeDto>>> ConsoleMe(CancellationToken cancellationToken) =>
        FromResult(await _authService.GetConsoleMeAsync(cancellationToken));
}
