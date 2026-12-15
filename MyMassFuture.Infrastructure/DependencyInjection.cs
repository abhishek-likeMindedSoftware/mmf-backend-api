using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Infrastructure.Auditing;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Infrastructure.Identity;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Infrastructure.Seeding;
using MyMassFuture.Infrastructure.Services;
using MyMassFuture.Shared.DTOs;

namespace MyMassFuture.Infrastructure;

/// <summary>Registers the Infrastructure layer (the axcces-manager <c>AddInfrastructure()</c> pattern).</summary>
public static class DependencyInjection
{
    public const string ConnectionStringName = "Default";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddDbContext<MyMassFutureDbContext>((sp, options) =>
        {
            var connectionString = sp.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionStringName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException($"ConnectionStrings:{ConnectionStringName} is not configured.");
            }

            options.UseSqlServer(connectionString, sql =>
            {
                sql.CommandTimeout(60);
                sql.EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(10), errorNumbersToAdd: null);
            });
        });

        // TryAdd so a host without HTTP requests (the seed loader, tests) can register its own first.
        services.AddHttpContextAccessor();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IClock, SystemClock>();
        services.TryAddScoped<ICurrentUser, CurrentUser>();
        services.TryAddScoped<IAuditContext, AuditContext>();

        services.TryAddSingleton<IAppEnvironment, AppEnvironment>();

        // Repositories (one DbContext per request, so they share the unit of work).
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<IContentRepository, ContentRepository>();
        services.AddScoped<IProfileRepository, ProfileRepository>();
        services.AddScoped<IReferenceRepository, ReferenceRepository>();
        services.AddScoped<IReferenceDataRepository, ReferenceDataRepository>();
        services.AddScoped<IStudentRepository, StudentRepository>();
        services.AddScoped<IOfferFileRepository, OfferFileRepository>();
        services.AddScoped<IWorkItemRepository, WorkItemRepository>();
        services.AddScoped<ILinkingRepository, LinkingRepository>();
        services.AddScoped<IPublicRepository, PublicRepository>();
        services.AddScoped<IOfferRepository, OfferRepository>();
        services.AddScoped<IClaimRepository, ClaimRepository>();
        services.AddScoped<IGuardianRepository, GuardianRepository>();
        services.AddScoped<IRecordsRepository, RecordsRepository>();
        services.TryAddSingleton<IGridQueryExecutor, EfGridQueryExecutor>();

        // Uploaded originals: a local folder until Azure Blob Storage comes with production hosting.
        services.AddOptions<FileStorageSettings>().BindConfiguration(FileStorageSettings.SectionName);
        services.TryAddSingleton<IFileStorage, LocalFileStorage>();

        // Email: the Pickup provider is the only one until B12 (EmailSettings validates the provider at start).
        services.TryAddSingleton<INotificationSender, PickupDirectoryEmailSender>();

        // Demo data seed: runs only when Seed:Enabled is true (SeedingExtensions.SeedDatabaseIfEnabledAsync).
        services.AddOptions<SeedSettings>().BindConfiguration(SeedSettings.SectionName);
        services.AddScoped<DatabaseSeeder>();

        return services;
    }
}
