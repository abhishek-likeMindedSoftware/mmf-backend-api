using Microsoft.AspNetCore.Authorization;
using MyMassFuture.Application.Interfaces.Services;

namespace MyMassFuture.Api.Auth;

/// <summary>The LinkedStudent policy's extra check: the caller's student record is linked (MASTER_PLAN.md section 5.3).</summary>
public sealed class LinkedStudentRequirement : IAuthorizationRequirement;

/// <summary>
/// Reads the link status on every request, so a record that becomes Locked or is unlinked loses access at once.
/// Scoped, because it uses the request's <see cref="IAuthService"/>.
/// </summary>
public sealed class LinkedStudentHandler : AuthorizationHandler<LinkedStudentRequirement>
{
    private readonly IAuthService _authService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public LinkedStudentHandler(IAuthService authService, IHttpContextAccessor httpContextAccessor)
    {
        _authService = authService;
        _httpContextAccessor = httpContextAccessor;
    }

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, LinkedStudentRequirement requirement)
    {
        var cancellationToken = _httpContextAccessor.HttpContext?.RequestAborted ?? CancellationToken.None;
        if (await _authService.IsCurrentStudentLinkedAsync(cancellationToken))
        {
            context.Succeed(requirement);
        }
    }
}
