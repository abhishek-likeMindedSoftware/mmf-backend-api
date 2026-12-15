using MyMassFuture.Application.Models.Auth;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>Creates access tokens and refresh token values (MASTER_PLAN.md section 5.2; axcces-manager <c>TokenService</c>).</summary>
public interface ITokenService
{
    /// <summary>A signed JWT for <paramref name="subject"/> in <paramref name="app"/>, valid for <c>Jwt:AccessTokenMinutes</c>.</summary>
    IssuedAccessToken CreateAccessToken(TokenSubject subject, string app, Guid sessionId);

    /// <summary>A new random refresh token, its hash for storage, and its expiry for <paramref name="app"/>.</summary>
    IssuedRefreshToken CreateRefreshToken(string app);
}
