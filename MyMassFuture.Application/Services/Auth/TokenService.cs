using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Auth;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;

namespace MyMassFuture.Application.Services.Auth;

/// <summary>
/// Access tokens and refresh token values (MASTER_PLAN.md section 5.2). Adapted from axcces-manager <c>TokenService</c>:
/// the refresh token is an opaque random value stored as a hash, not a second JWT, and every time comes from <see cref="IClock"/>.
/// </summary>
public sealed class TokenService : ITokenService
{
    private static readonly JsonWebTokenHandler Handler = new();

    private readonly JwtSettings _jwt;
    private readonly IClock _clock;
    private readonly SigningCredentials _signingCredentials;

    public TokenService(IOptions<JwtSettings> jwtOptions, IClock clock)
    {
        _jwt = jwtOptions.Value;
        _clock = clock;
        _signingCredentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.Key)), SecurityAlgorithms.HmacSha256);
    }

    public IssuedAccessToken CreateAccessToken(TokenSubject subject, string app, Guid sessionId, Impersonator? impersonator = null)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(app);

        var claims = new List<Claim>
        {
            new(MmfClaimTypes.Subject, subject.UserId.ToString()),
            new(MmfClaimTypes.Name, subject.UserName),
            new(MmfClaimTypes.Email, subject.Email),
            new(MmfClaimTypes.SessionId, sessionId.ToString()),
            new(MmfClaimTypes.App, app),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
        };
        claims.AddRange(subject.Roles.Select(role => new Claim(MmfClaimTypes.Role, role)));
        AddIfSet(claims, MmfClaimTypes.StudentId, subject.StudentId);
        AddIfSet(claims, MmfClaimTypes.GuardianId, subject.GuardianId);
        AddIfSet(claims, MmfClaimTypes.InstitutionId, subject.InstitutionId);

        var lifetime = TimeSpan.FromMinutes(_jwt.AccessTokenMinutes);
        if (impersonator is not null)
        {
            claims.Add(new Claim(MmfClaimTypes.Scope, TokenScopes.Impersonation));
            claims.Add(new Claim(MmfClaimTypes.Actor, impersonator.UserName));
            claims.Add(new Claim(MmfClaimTypes.ImpersonatorId, impersonator.UserId.ToString()));
            lifetime = Shortest(lifetime, impersonator.EndsAt);
        }

        return Sign(claims, lifetime);
    }

    public IssuedAccessToken CreatePreviewToken(Guid staffUserId, string staffUserName, string? staffEmail, Guid studentId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(staffUserName);

        // A session of its own: nothing refreshes it, and signing out of the console does not need to end it (it lasts five minutes).
        var claims = new List<Claim>
        {
            new(MmfClaimTypes.Subject, staffUserId.ToString()),
            new(MmfClaimTypes.Name, staffUserName),
            new(MmfClaimTypes.Email, staffEmail ?? string.Empty),
            new(MmfClaimTypes.SessionId, Guid.NewGuid().ToString()),
            new(MmfClaimTypes.App, AppNames.Portal),
            new(MmfClaimTypes.Role, RoleConstants.Student),
            new(MmfClaimTypes.StudentId, studentId.ToString()),
            new(MmfClaimTypes.Scope, TokenScopes.Preview),
            new(MmfClaimTypes.Actor, staffUserName),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
        };
        return Sign(claims, TimeSpan.FromMinutes(ITokenService.PreviewTokenMinutes));
    }

    private IssuedAccessToken Sign(List<Claim> claims, TimeSpan lifetime)
    {
        var now = _clock.UtcNow;
        var expiresAt = now.Add(lifetime);
        var token = Handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _jwt.Issuer,
            Audience = _jwt.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now,
            NotBefore = now,
            Expires = expiresAt,
            SigningCredentials = _signingCredentials,
        });

        return new IssuedAccessToken(token, expiresAt);
    }

    public IssuedRefreshToken CreateRefreshToken(string app, DateTime? notAfter = null)
    {
        var lifetime = app switch
        {
            AppNames.Portal => TimeSpan.FromDays(_jwt.PortalRefreshTokenDays),
            AppNames.Console => TimeSpan.FromHours(_jwt.ConsoleRefreshTokenHours),
            _ => throw new ArgumentOutOfRangeException(nameof(app), app, "Unknown app."),
        };

        if (notAfter is { } end)
        {
            lifetime = Shortest(lifetime, end);
        }

        var token = SecureToken.Create();
        return new IssuedRefreshToken(token, SecureToken.Hash(token), _clock.UtcNow.Add(lifetime));
    }

    /// <summary><paramref name="lifetime"/>, cut short so it ends by <paramref name="end"/> (UTC); never negative.</summary>
    private TimeSpan Shortest(TimeSpan lifetime, DateTime end)
    {
        var remaining = end - _clock.UtcNow;
        return remaining < lifetime ? (remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero) : lifetime;
    }

    private static void AddIfSet(List<Claim> claims, string type, Guid? value)
    {
        if (value is { } id)
        {
            claims.Add(new Claim(type, id.ToString()));
        }
    }
}
