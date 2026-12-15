using System.Net;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Middlewares;

/// <summary>
/// A staff "View as student" token may only read (MASTER_PLAN.md section 5.2, like axcces-manager
/// <c>ScopedTokenGuardMiddleware</c>): GET on <c>/api/portal/*</c> and <c>GET /api/auth/me</c>. Anything else is
/// 403 PREVIEW_READ_ONLY. Runs after authentication, before authorization.
/// </summary>
public sealed class PreviewTokenGuardMiddleware
{
    private readonly RequestDelegate _next;

    public PreviewTokenGuardMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public Task InvokeAsync(HttpContext context)
    {
        if (!context.User.HasClaim(MmfClaimTypes.Scope, TokenScopes.Preview) || IsAllowed(context.Request))
        {
            return _next(context);
        }

        return ApiResponses.WriteAsync(context.Response, HttpStatusCode.Forbidden,
            "This is a read-only preview. Changes are not allowed.", ErrorCodes.PreviewReadOnly);
    }

    private static bool IsAllowed(HttpRequest request) =>
        (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
        && (request.Path.StartsWithSegments("/api/portal") || request.Path.Equals("/api/auth/me", StringComparison.OrdinalIgnoreCase));
}
