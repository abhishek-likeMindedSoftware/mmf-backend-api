using Microsoft.Extensions.DependencyInjection;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>Runs the demo data seed from a host (the API at startup, or the seed console app).</summary>
public static class SeedingExtensions
{
    /// <summary>Loads the demo data when <c>Seed:Enabled</c> is true; see <see cref="DatabaseSeeder"/>.</summary>
    public static async Task<SeedOutcome> SeedDatabaseIfEnabledAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync(cancellationToken);
    }
}
