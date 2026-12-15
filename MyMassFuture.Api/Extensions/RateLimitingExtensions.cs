using System.Net;
using System.Threading.RateLimiting;

namespace MyMassFuture.Api.Extensions;

/// <summary>Rate limit policy names. Apply with <c>[EnableRateLimiting(RateLimitPolicies.Auth)]</c>.</summary>
public static class RateLimitPolicies
{
    /// <summary>Register, sign-in, forgot password: per caller IP.</summary>
    public const string Auth = "auth";

    /// <summary>Anonymous public and content endpoints: per caller IP.</summary>
    public const string Public = "public";
}

/// <summary>
/// Named policies only, no global limiter (as axcces-manager). Counts are per app instance.
/// Limits come from <c>RateLimits:AuthPerMinute</c> and <c>RateLimits:PublicPerMinute</c>.
/// </summary>
public static class RateLimitingExtensions
{
    public static IServiceCollection AddMmfRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var authPerMinute = configuration.GetValue("RateLimits:AuthPerMinute", 10);
        var publicPerMinute = configuration.GetValue("RateLimits:PublicPerMinute", 120);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) => new ValueTask(ApiResponses.WriteAsync(
                context.HttpContext.Response, HttpStatusCode.TooManyRequests, "Too many requests. Please wait a minute and try again."));

            options.AddPolicy(RateLimitPolicies.Auth, context => PerIp(context, RateLimitPolicies.Auth, authPerMinute));
            options.AddPolicy(RateLimitPolicies.Public, context => PerIp(context, RateLimitPolicies.Public, publicPerMinute));
        });

        return services;
    }

    private static RateLimitPartition<string> PerIp(HttpContext context, string policy, int permitsPerMinute) =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: $"{policy}|{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitsPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            });
}
