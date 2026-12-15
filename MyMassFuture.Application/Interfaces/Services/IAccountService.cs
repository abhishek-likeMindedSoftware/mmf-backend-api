using MyMassFuture.Application.Models.Auth;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Auth;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>Account lifecycle: registration, email verification, forgot, reset and change password (MASTER_PLAN.md section 5.1).</summary>
public interface IAccountService
{
    /// <summary>A student account; sends the verification email. Errors: AUTH_EMAIL_TAKEN, AUTH_WEAK_PASSWORD.</summary>
    Task<ServiceResult<RegisterResponse>> RegisterStudentAsync(RegisterRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// A guardian account from an invite, signed in. The invite proves the email, so it is verified. Accepting the invite
    /// is a separate step (B10). Errors: GUARDIAN_INVITE_EXPIRED, GUARDIAN_INVITE_EMAIL_MISMATCH, AUTH_EMAIL_TAKEN, AUTH_WEAK_PASSWORD.
    /// </summary>
    Task<ServiceResult<AuthSession<MeDto>>> RegisterGuardianAsync(GuardianRegisterRequest request, CancellationToken cancellationToken);

    /// <summary>Error: AUTH_TOKEN_INVALID.</summary>
    Task<ServiceResult<VerifyEmailResponse>> VerifyEmailAsync(VerifyEmailRequest request, CancellationToken cancellationToken);

    /// <summary>Sends a reset link when an active account has this email. Always succeeds, so it reveals nothing.</summary>
    Task<ServiceResult> ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken cancellationToken);

    /// <summary>Sets the new password and ends every session. Errors: AUTH_TOKEN_INVALID, AUTH_WEAK_PASSWORD.</summary>
    Task<ServiceResult> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Changes the caller's password and ends their other sessions. Returns <see cref="ConsoleMeDto"/> for a console
    /// caller and <see cref="MeDto"/> for a portal caller. Errors: AUTH_INVALID_CREDENTIALS, AUTH_WEAK_PASSWORD, AUTH_PASSWORD_REUSED.
    /// </summary>
    Task<ServiceResult<object>> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken);
}
