using System.Net;

namespace MyMassFuture.Api.Middlewares;

/// <summary>
/// The one place unexpected errors are handled (axcces-manager <c>LoggingMiddleware</c>, with the envelope):
/// logs the exception and returns a 500 <c>ApiResponse</c> with no internals. The correlation id in the
/// <c>X-Correlation-Id</c> header ties the response to the log entry.
/// </summary>
public sealed class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The caller went away; nothing to answer and nothing wrong.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);

            if (context.Response.HasStarted)
            {
                throw;
            }

            context.Response.Clear();
            await ApiResponses.WriteAsync(context.Response, HttpStatusCode.InternalServerError,
                "Something went wrong on our side. Please try again.");
        }
    }
}
