using MyMassFuture.Infrastructure.Data;

namespace MyMassFuture.Api.Extensions;

/// <summary>
/// <c>/health</c>: the process is up (no dependencies). <c>/health/ready</c>: the database answers.
/// Both anonymous, so load balancers can call them.
/// </summary>
public static class HealthCheckExtensions
{
    private const string ReadyTag = "ready";

    public static IServiceCollection AddMmfHealthChecks(this IServiceCollection services)
    {
        services.AddHealthChecks()
            .AddDbContextCheck<MyMassFutureDbContext>("database", tags: [ReadyTag]);

        return services;
    }

    public static WebApplication MapMmfHealthChecks(this WebApplication app)
    {
        app.MapHealthChecks("/health", new() { Predicate = _ => false }).AllowAnonymous();
        app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains(ReadyTag) }).AllowAnonymous();
        return app;
    }
}
