using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using MyMassFuture.Api.Auth;
using MyMassFuture.Application.Models.Auth;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.DTOs.Auth;

namespace MyMassFuture.Api.Controllers;

/// <summary>
/// Turns a signed-in session into the response: the refresh token goes to its HttpOnly cookie, the access token and
/// user go to the body. Shared by the auth and demo controllers.
/// </summary>
public abstract class AuthControllerBase : ApiControllerBase
{
    protected AuthControllerBase(IOptions<AuthSettings> authOptions)
    {
        CrossSiteCookies = authOptions.Value.CrossSiteCookies;
    }

    /// <summary><c>Auth:CrossSiteCookies</c>: the refresh cookie's form (<see cref="SessionCookieOptions"/>).</summary>
    protected bool CrossSiteCookies { get; }

    protected ActionResult<ApiResponse<LoginResponse>> PortalSession(ServiceResult<AuthSession<MeDto>> result)
    {
        if (!result.Success || result.Data is not { } session)
        {
            return Failure(result);
        }

        RefreshCookies.Set(Response, session.App, session.RefreshToken, session.RefreshTokenExpiresAt, CrossSiteCookies);
        return FromResult(ServiceResult<LoginResponse>.Ok(new LoginResponse(session.AccessToken, session.AccessTokenExpiresAt, session.User), result.Message));
    }

    protected ActionResult<ApiResponse<ConsoleLoginResponse>> ConsoleSession(ServiceResult<AuthSession<ConsoleMeDto>> result)
    {
        if (!result.Success || result.Data is not { } session)
        {
            return Failure(result);
        }

        RefreshCookies.Set(Response, session.App, session.RefreshToken, session.RefreshTokenExpiresAt, CrossSiteCookies);
        return FromResult(ServiceResult<ConsoleLoginResponse>.Ok(new ConsoleLoginResponse(session.AccessToken, session.AccessTokenExpiresAt, session.User), result.Message));
    }
}
