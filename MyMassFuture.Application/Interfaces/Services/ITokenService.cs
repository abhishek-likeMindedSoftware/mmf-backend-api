using MyMassFuture.Application.Models.Auth;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>Creates access tokens and refresh token values (MASTER_PLAN.md section 5.2; axcces-manager <c>TokenService</c>).</summary>
public interface ITokenService
{
    /// <summary>How long a "View as student" token lasts.</summary>
    const int PreviewTokenMinutes = 5;

    /// <summary>A signed JWT for <paramref name="subject"/> in <paramref name="app"/>, valid for <c>Jwt:AccessTokenMinutes</c>.</summary>
    IssuedAccessToken CreateAccessToken(TokenSubject subject, string app, Guid sessionId);

    /// <summary>
    /// A staff "View as student" token (MASTER_PLAN.md section 5.2): portal app, the Student role, <c>student_id</c>, <c>scope=preview</c> and the
    /// staff user as <c>act</c>. Its <c>sub</c> is the staff user, so anything stamped or audited names the real person. Valid for
    /// <see cref="PreviewTokenMinutes"/> minutes, with no refresh token.
    /// </summary>
    IssuedAccessToken CreatePreviewToken(Guid staffUserId, string staffUserName, string? staffEmail, Guid studentId);

    /// <summary>A new random refresh token, its hash for storage, and its expiry for <paramref name="app"/>.</summary>
    IssuedRefreshToken CreateRefreshToken(string app);
}
