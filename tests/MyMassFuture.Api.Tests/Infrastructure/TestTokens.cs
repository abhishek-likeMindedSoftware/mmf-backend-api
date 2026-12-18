using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Infrastructure;

/// <summary>Mints access tokens shaped like the ones TokenService will issue (MASTER_PLAN.md section 5.2).</summary>
public static class TestTokens
{
    public static string Create(
        string app, IEnumerable<string> roles, IDictionary<string, string>? extraClaims = null, TimeSpan? lifetime = null, Guid? subject = null)
    {
        var claims = new List<Claim>
        {
            new(MmfClaimTypes.Subject, (subject ?? Guid.NewGuid()).ToString()),
            new(MmfClaimTypes.Name, "test.user"),
            new(MmfClaimTypes.App, app),
        };
        claims.AddRange(roles.Select(r => new Claim(MmfClaimTypes.Role, r)));
        if (extraClaims is not null)
        {
            claims.AddRange(extraClaims.Select(kv => new Claim(kv.Key, kv.Value)));
        }

        var now = DateTime.UtcNow;
        var expires = now.Add(lifetime ?? TimeSpan.FromMinutes(30));
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = ApiFactory.Issuer,
            Audience = ApiFactory.Audience,
            Subject = new ClaimsIdentity(claims),
            NotBefore = expires < now ? expires.AddMinutes(-1) : now,
            Expires = expires,
            IssuedAt = expires < now ? expires.AddMinutes(-1) : now,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(ApiFactory.SigningKey)), SecurityAlgorithms.HmacSha256),
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    public static string Staff(string role = RoleConstants.OperationsAnalyst) => Create(AppNames.Console, [role]);

    public static string Student(Guid? userId = null, Guid? studentId = null) =>
        Create(AppNames.Portal, [RoleConstants.Student],
            new Dictionary<string, string> { [MmfClaimTypes.StudentId] = (studentId ?? Guid.NewGuid()).ToString() }, subject: userId);

    /// <summary>A staff "View as student" token, shaped as MASTER_PLAN.md section 5.2 describes.</summary>
    public static string Preview(Guid studentId) =>
        Create(AppNames.Portal, [RoleConstants.Student], new Dictionary<string, string>
        {
            [MmfClaimTypes.StudentId] = studentId.ToString(),
            [MmfClaimTypes.Scope] = TokenScopes.Preview,
            [MmfClaimTypes.Actor] = "luis.ortega@example.org",
        });

    /// <summary>A staff "Impersonate" token: the student's account as <c>sub</c>, the staff user as <c>act</c> and <c>impersonator_id</c>.</summary>
    public static string Impersonation(Guid? studentId = null) =>
        Create(AppNames.Portal, [RoleConstants.Student], new Dictionary<string, string>
        {
            [MmfClaimTypes.StudentId] = (studentId ?? Guid.NewGuid()).ToString(),
            [MmfClaimTypes.Scope] = TokenScopes.Impersonation,
            [MmfClaimTypes.Actor] = "luis.ortega",
            [MmfClaimTypes.ImpersonatorId] = Guid.NewGuid().ToString(),
        });
}
