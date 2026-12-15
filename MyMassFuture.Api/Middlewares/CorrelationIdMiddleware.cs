using System.Text.RegularExpressions;
using Serilog.Context;

namespace MyMassFuture.Api.Middlewares;

/// <summary>
/// Gives every request a correlation id: the caller's <c>X-Correlation-Id</c> when it is safe, otherwise a new one.
/// It becomes <c>HttpContext.TraceIdentifier</c> (read by <c>ICurrentUser.CorrelationId</c> for AuditLog),
/// the <c>CorrelationId</c> log property, and the response header.
/// </summary>
public sealed partial class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-Id";

    private readonly RequestDelegate _next;

    public CorrelationIdMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var incoming = context.Request.Headers[HeaderName].ToString();
        var correlationId = SafeId().IsMatch(incoming) ? incoming : Guid.NewGuid().ToString("N");

        context.TraceIdentifier = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            await _next(context);
        }
    }

    /// <summary>Letters, digits and dashes, up to 64 characters, so a caller cannot inject into logs or headers.</summary>
    [GeneratedRegex("^[A-Za-z0-9-]{8,64}$")]
    private static partial Regex SafeId();
}
