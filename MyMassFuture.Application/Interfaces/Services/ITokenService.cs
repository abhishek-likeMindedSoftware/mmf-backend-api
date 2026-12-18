using MyMassFuture.Application.Models.Auth;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>Creates access tokens and refresh token values (MASTER_PLAN.md section 5.2; axcces-manager <c>TokenService</c>).</summary>
public interface ITokenService
{
    /// <summary>How long a "View as student" token lasts.</summary>
    const int PreviewTokenMinutes = 5;

    /// <summary>
    /// A signed JWT for <paramref name="subject"/> in <paramref name="app"/>, valid for <c>Jwt:AccessTokenMinutes</c>. With
    /// <paramref name="impersonator"/>, an impersonation token: <c>scope=impersonation</c>, the staff user as <c>act</c> and
    /// <c>impersonator_id</c>, and never valid past <see cref="Impersonator.EndsAt"/>.
    /// </summary>
    IssuedAccessToken CreateAccessToken(TokenSubject subject, string app, Guid sessionId, Impersonator? impersonator = null);

    /// <summary>
    /// A staff "View as student" token (MASTER_PLAN.md section 5.2): portal app, the Student role, <c>student_id</c>, <c>scope=preview</c> and the
    /// staff user as <c>act</c>. Its <c>sub</c> is the staff user, so anything stamped or audited names the real person. Valid for
    /// <see cref="PreviewTokenMinutes"/> minutes, with no refresh token.
    /// </summary>
    IssuedAccessToken CreatePreviewToken(Guid staffUserId, string staffUserName, string? staffEmail, Guid studentId);

    /// <summary>
    /// A new random refresh token, its hash for storage, and its expiry for <paramref name="app"/>; never later than
    /// <paramref name="notAfter"/> when it is set (an impersonation session).
    /// </summary>
    IssuedRefreshToken CreateRefreshToken(string app, DateTime? notAfter = null);
}
