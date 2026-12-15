using MyMassFuture.Infrastructure.Services;

namespace MyMassFuture.Api.Extensions;

public static class HostEnvironmentExtensions
{
    /// <summary>The Demo environment (persona sign-in, captured outbox, demo reset).</summary>
    public static bool IsDemo(this IHostEnvironment environment) =>
        environment.IsEnvironment(AppEnvironment.DemoEnvironmentName);

    /// <summary>Swagger is served in Development and Demo only (MASTER_PLAN.md section 4).</summary>
    public static bool IsSwaggerEnabled(this IHostEnvironment environment) =>
        environment.IsDevelopment() || environment.IsDemo();
}
