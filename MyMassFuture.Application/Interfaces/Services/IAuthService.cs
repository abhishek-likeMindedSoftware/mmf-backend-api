using MyMassFuture.Application.Models.Auth;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Auth;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>Sign-in, refresh rotation, sign-out and "who am I" (MASTER_PLAN.md sections 5.1 to 5.5).</summary>
public interface IAuthService
{
    /// <summary>Student or guardian sign-in. Errors: AUTH_INVALID_CREDENTIALS, AUTH_LOCKED_OUT, AUTH_EMAIL_NOT_VERIFIED.</summary>
    Task<ServiceResult<AuthSession<MeDto>>> SignInPortalAsync(LoginRequest request, CancellationToken cancellationToken);

    /// <summary>Staff or institution sign-in. Errors: AUTH_INVALID_CREDENTIALS, AUTH_LOCKED_OUT.</summary>
    Task<ServiceResult<AuthSession<ConsoleMeDto>>> SignInConsoleAsync(LoginRequest request, CancellationToken cancellationToken);

    /// <summary>A new token pair from the portal refresh cookie; the old token is retired. 401 AUTH_SESSION_ENDED otherwise.</summary>
    Task<ServiceResult<AuthSession<MeDto>>> RefreshPortalAsync(string? refreshToken, CancellationToken cancellationToken);

    /// <summary>A new token pair from the console refresh cookie; the old token is retired. 401 AUTH_SESSION_ENDED otherwise.</summary>
    Task<ServiceResult<AuthSession<ConsoleMeDto>>> RefreshConsoleAsync(string? refreshToken, CancellationToken cancellationToken);

    /// <summary>Revokes the caller's session (and the cookie's, when it is the caller's). Always succeeds.</summary>
    Task<ServiceResult> SignOutAsync(string? refreshToken, CancellationToken cancellationToken);

    /// <summary>The portal caller, or the student being viewed for a preview token.</summary>
    Task<ServiceResult<MeDto>> GetPortalMeAsync(CancellationToken cancellationToken);

    Task<ServiceResult<ConsoleMeDto>> GetConsoleMeAsync(CancellationToken cancellationToken);

    /// <summary>The LinkedStudent policy check: the caller's student record is linked (for a preview, the viewed record).</summary>
    Task<bool> IsCurrentStudentLinkedAsync(CancellationToken cancellationToken);
}
