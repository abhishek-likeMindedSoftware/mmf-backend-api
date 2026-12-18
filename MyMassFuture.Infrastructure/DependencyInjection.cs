using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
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
        services.AddScoped<IInstitutionRepository, InstitutionRepository>();
        services.AddScoped<IAuditRepository, AuditRepository>();
        services.AddScoped<IReportRepository, ReportRepository>();
        services.AddScoped<ISavedReportRepository, SavedReportRepository>();
        services.AddScoped<IOfferFileRepository, OfferFileRepository>();
        services.AddScoped<IWorkItemRepository, WorkItemRepository>();
        services.AddScoped<ICorrectionRepository, CorrectionRepository>();
        services.AddScoped<ILinkingRepository, LinkingRepository>();
        services.AddScoped<IPublicRepository, PublicRepository>();
        services.AddScoped<IOfferRepository, OfferRepository>();
        services.AddScoped<IClaimRepository, ClaimRepository>();
        services.AddScoped<IReminderRepository, ReminderRepository>();
        services.AddScoped<IGuardianRepository, GuardianRepository>();
        services.AddScoped<IRecordsRepository, RecordsRepository>();
        services.AddScoped<IMergeSourceRepository, MergeSourceRepository>();
        services.AddScoped<IInvitationRepository, InvitationRepository>();
        services.AddScoped<IStudentImportRepository, StudentImportRepository>();
        services.AddScoped<IOverviewRepository, OverviewRepository>();
        services.AddScoped<IAttentionRepository, AttentionRepository>();
        services.AddScoped<IDeliveryRepository, DeliveryRepository>();
        services.AddScoped<IDataSourceRepository, DataSourceRepository>();
        services.TryAddSingleton<IGridQueryExecutor, EfGridQueryExecutor>();

        // Enrollment intent records to the colleges (03-business-rules.md section 6); the timeout is per send.
        services.AddOptions<DeliverySettings>().BindConfiguration(DeliverySettings.SectionName);
        services.AddHttpClient(HttpInstitutionDeliverySender.HttpClientName, client => client.Timeout = Timeout.InfiniteTimeSpan);
        services.TryAddScoped<IInstitutionDeliverySender, HttpInstitutionDeliverySender>();

        // Stored files: the Azure Blob container when its connection string is set, else a local folder (never in production).
        services.AddOptions<FileStorageSettings>().BindConfiguration(FileStorageSettings.SectionName);
        services.AddOptions<AzureBlobSettings>().BindConfiguration(AzureBlobSettings.SectionName);
        services.TryAddSingleton<IFileStorage>(sp =>
        {
            var useAzure = !string.IsNullOrWhiteSpace(sp.GetRequiredService<IOptions<AzureBlobSettings>>().Value.BlobConString)
                || sp.GetRequiredService<IHostEnvironment>().IsProduction();
            return useAzure
                ? ActivatorUtilities.CreateInstance<AzureBlobFileStorage>(sp)
                : ActivatorUtilities.CreateInstance<LocalFileStorage>(sp);
        });

        // DOCX document templates and their rendering (MASTER_PLAN.md section 10.1). The DevExpress renderer reads, fills and exports DOCX to PDF.
        services.AddScoped<IDocumentTemplateRepository, DocumentTemplateRepository>();
        services.TryAddSingleton<IDocumentRenderer, DevExpressDocumentRenderer>();

        // Email: Email:Provider picks Pickup or SendGrid (EmailSettings is validated at start). With demo features on
        // (Development and Demo) a sent email is also kept for the console Outbox; every attempt is written to NotificationLog.
        services.AddHttpClient(SendGridEmailSender.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(30));
        services.TryAddSingleton<PickupDirectoryEmailSender>();
        services.TryAddSingleton<SendGridEmailSender>();
        services.TryAddSingleton<INotificationSender>(sp =>
        {
            var useSendGrid = sp.GetRequiredService<IOptions<EmailSettings>>().Value.UsesSendGrid;
            INotificationSender sender = useSendGrid
                ? sp.GetRequiredService<SendGridEmailSender>()
                : sp.GetRequiredService<PickupDirectoryEmailSender>();
            var scopes = sp.GetRequiredService<IServiceScopeFactory>();
            var clock = sp.GetRequiredService<IClock>();
            if (sp.GetRequiredService<IAppEnvironment>().DemoEnabled)
            {
                sender = new OutboxCapturingSender(sender, scopes, clock, sp.GetRequiredService<ILogger<OutboxCapturingSender>>());
            }

            var provider = useSendGrid ? EmailSettings.SendGridProvider : EmailSettings.PickupProvider;
            return new LoggingEmailSender(sender, provider, scopes, clock, sp.GetRequiredService<ILogger<LoggingEmailSender>>());
        });

        // Demo data seed: runs only when Seed:Enabled is true (SeedingExtensions.SeedDatabaseIfEnabledAsync).
        services.AddOptions<SeedSettings>().BindConfiguration(SeedSettings.SectionName);
        services.AddScoped<DatabaseSeeder>();

        // The Demo menu: the captured outbox and Reset demo (the service refuses both unless demo features are on).
        services.AddScoped<IOutboxRepository, OutboxRepository>();
        services.AddScoped<IDemoResetter, DemoResetter>();

        // Seed missing system content (Super Administrators, every environment).
        services.AddScoped<ISystemContentSeeder, SystemContentSeeder>();

        return services;
    }
}
