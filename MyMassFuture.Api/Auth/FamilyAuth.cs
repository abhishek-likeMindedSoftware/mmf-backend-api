using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;

namespace MyMassFuture.Api.Auth;

/// <summary>
/// The family session (E21): a guardian who opened a secure link gets a short signed token in an HttpOnly cookie scoped to
/// <c>/api/family</c>. It names one invitation and one student, carries no account, and is read by its own scheme only.
/// </summary>
public static class FamilyAuth
{
    public const string Scheme = "Family";
    public const string CookieName = "mmf_family";
    public const string CookiePath = "/api/family";
    public const int SessionMinutes = 240;

    public static void SignIn(HttpResponse response, JwtSettings jwt, Guid accessId, Guid guardianId, Guid studentId, string name, DateTime now, bool crossSite)
    {
        var expires = now.AddMinutes(SessionMinutes);
        var claims = new List<Claim>
        {
            new(MmfClaimTypes.Name, name),
            new(MmfClaimTypes.Role, RoleConstants.Guardian),
            new(MmfClaimTypes.App, AppNames.Family),
            new(MmfClaimTypes.AccessId, accessId.ToString()),
            new(MmfClaimTypes.GuardianId, guardianId.ToString()),
            new(MmfClaimTypes.StudentId, studentId.ToString()),
        };
        var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(jwt.Issuer, jwt.Audience, claims, now, expires, credentials);
        response.Cookies.Append(CookieName, new JwtSecurityTokenHandler().WriteToken(token), SessionCookieOptions.Create(CookiePath, expires, crossSite));
    }

    public static void SignOut(HttpResponse response, bool crossSite) => SessionCookieOptions.Clear(response, CookieName, CookiePath, crossSite);
}
