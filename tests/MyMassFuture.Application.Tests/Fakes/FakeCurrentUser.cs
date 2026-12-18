using Microsoft.IdentityModel.JsonWebTokens;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Fakes;

/// <summary>A caller the test sets. Defaults to <c>system</c>.</summary>
public sealed class FakeCurrentUser : ICurrentUser
{
    public bool IsAuthenticated { get; set; }
    public Guid? UserId { get; set; }
    public string? UserName { get; set; }
    public string? Email { get; set; }
    public IReadOnlyCollection<string> Roles { get; set; } = [];
    public string? App { get; set; }
    public Guid? SessionId { get; set; }
    public Guid? StudentId { get; set; }
    public Guid? GuardianId { get; set; }
    public Guid? GuardianAccessId { get; set; }
    public Guid? InstitutionId { get; set; }
    public bool IsPreview { get; set; }
    public Guid? ImpersonatorId { get; set; }
    public bool IsImpersonating => ImpersonatorId is not null;
    public Guid? AuditUserId => ImpersonatorId ?? UserId;
    public ActorType ActorType { get; set; } = ActorType.System;
    public string ActorId { get; set; } = "system";
    public string? CorrelationId { get; set; }
    public string? IpAddress { get; set; }

    public bool IsInRole(string role) => Roles.Contains(role);

    /// <summary>The caller an access token makes, as the JWT middleware and <c>CurrentUser</c> would read it.</summary>
    public static FakeCurrentUser FromAccessToken(string accessToken)
    {
        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(accessToken);
        string? Claim(string type) => jwt.Claims.FirstOrDefault(c => c.Type == type)?.Value;
        Guid? GuidClaim(string type) => Guid.TryParse(Claim(type), out var id) ? id : null;

        var roles = jwt.Claims.Where(c => c.Type == MmfClaimTypes.Role).Select(c => c.Value).ToArray();
        var impersonatorId = Claim(MmfClaimTypes.Scope) == TokenScopes.Impersonation ? GuidClaim(MmfClaimTypes.ImpersonatorId) : null;
        var user = new FakeCurrentUser
        {
            IsAuthenticated = true,
            UserId = GuidClaim(MmfClaimTypes.Subject),
            UserName = Claim(MmfClaimTypes.Name),
            Email = Claim(MmfClaimTypes.Email),
            Roles = roles,
            App = Claim(MmfClaimTypes.App),
            SessionId = GuidClaim(MmfClaimTypes.SessionId),
            StudentId = GuidClaim(MmfClaimTypes.StudentId),
            GuardianId = GuidClaim(MmfClaimTypes.GuardianId),
            InstitutionId = GuidClaim(MmfClaimTypes.InstitutionId),
            ImpersonatorId = impersonatorId,
            ActorType = roles.Contains(RoleConstants.Student) && impersonatorId is null ? ActorType.Student : ActorType.Staff,
        };

        if (impersonatorId is not null)
        {
            user.ActorId = $"staff:{Claim(MmfClaimTypes.Actor)}";
        }

        return user;
    }

    public static FakeCurrentUser Student(Guid studentId) => new()
    {
        IsAuthenticated = true,
        UserId = Guid.NewGuid(),
        Roles = [RoleConstants.Student],
        App = AppNames.Portal,
        StudentId = studentId,
        ActorType = ActorType.Student,
        ActorId = $"student:{studentId}",
    };

    public static FakeCurrentUser Staff(string userName, string role = RoleConstants.OperationsAnalyst) => new()
    {
        IsAuthenticated = true,
        UserId = Guid.NewGuid(),
        UserName = userName,
        Roles = [role],
        App = AppNames.Console,
        ActorType = ActorType.Staff,
        ActorId = $"staff:{userName}",
    };
}
