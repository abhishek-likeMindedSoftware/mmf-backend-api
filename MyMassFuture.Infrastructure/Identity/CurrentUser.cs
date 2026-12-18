using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Identity;

/// <summary>
/// <see cref="ICurrentUser"/> from the JWT claims on the current request. Adapted from axcces-manager
/// <c>UserContext</c> without the XAF user-id forwarding. With no request (a job), the caller is <c>system</c>.
/// </summary>
public sealed class CurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentUser(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    private ClaimsPrincipal? Principal => _httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated ?? false;

    public Guid? UserId => GuidClaim(MmfClaimTypes.Subject);

    public string? UserName => Claim(MmfClaimTypes.Name) ?? Email;

    public string? Email => Claim(MmfClaimTypes.Email);

    public IReadOnlyCollection<string> Roles =>
        IsAuthenticated
            ? Principal!.FindAll(MmfClaimTypes.Role).Select(c => c.Value).Distinct(StringComparer.Ordinal).ToArray()
            : [];

    public string? App => Claim(MmfClaimTypes.App);

    public Guid? SessionId => GuidClaim(MmfClaimTypes.SessionId);

    public Guid? StudentId => GuidClaim(MmfClaimTypes.StudentId);

    public Guid? GuardianId => GuidClaim(MmfClaimTypes.GuardianId);

    public Guid? GuardianAccessId => GuidClaim(MmfClaimTypes.AccessId);

    public Guid? InstitutionId => GuidClaim(MmfClaimTypes.InstitutionId);

    public bool IsPreview => string.Equals(Claim(MmfClaimTypes.Scope), TokenScopes.Preview, StringComparison.Ordinal);

    // Both claims, so a token with only one of them is never taken for an impersonation.
    public bool IsImpersonating =>
        string.Equals(Claim(MmfClaimTypes.Scope), TokenScopes.Impersonation, StringComparison.Ordinal) && GuidClaim(MmfClaimTypes.ImpersonatorId) is not null;

    public Guid? ImpersonatorId => IsImpersonating ? GuidClaim(MmfClaimTypes.ImpersonatorId) : null;

    public Guid? AuditUserId => ImpersonatorId ?? UserId;

    public ActorType ActorType => IsAuthenticated ? ActorIdentity.TypeFor(Roles, IsPreview || IsImpersonating) : ActorType.System;

    // For a preview or impersonation token the readable name is the staff user behind it (act), not the student.
    public string ActorId => ActorIdentity.IdFor(ActorType, IsPreview || IsImpersonating ? Claim(MmfClaimTypes.Actor) : UserName, UserId, StudentId, GuardianId);

    public string? CorrelationId => _httpContextAccessor.HttpContext?.TraceIdentifier;

    public string? IpAddress => _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public bool IsInRole(string role) =>
        IsAuthenticated && Principal!.HasClaim(MmfClaimTypes.Role, role);

    private string? Claim(string type) => IsAuthenticated ? Principal!.FindFirst(type)?.Value : null;

    private Guid? GuidClaim(string type) => Guid.TryParse(Claim(type), out var value) ? value : null;
}
