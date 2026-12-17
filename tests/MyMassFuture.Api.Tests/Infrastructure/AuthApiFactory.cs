using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.TestSupport;

namespace MyMassFuture.Api.Tests.Infrastructure;

/// <summary>
/// The real API on a SQLite in-memory database, with the probe controller, a recording email sender and a high
/// sign-in rate limit, for the auth endpoint tests. Seed with <see cref="SeedAsync{T}"/>.
/// </summary>
public class AuthApiFactory : ApiFactory
{
    private readonly SqliteConnection _connection = SqliteTestConnection.OpenInMemory();
    private bool _created;

    public RecordingNotificationSender Email { get; } = new();

    protected virtual bool DemoEnabled => true;

    protected virtual bool CrossSiteCookies => false;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Demo:Enabled", DemoEnabled ? "true" : "false");
        builder.UseSetting("Auth:CrossSiteCookies", CrossSiteCookies ? "true" : "false");
        // Every test request comes from the same address; the real limit would throttle the suite.
        builder.UseSetting("RateLimits:AuthPerMinute", "10000");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<MyMassFutureDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<MyMassFutureDbContext>>();
            services.AddDbContext<MyMassFutureDbContext>(options => options.UseSqlite(_connection));

            services.RemoveAll<INotificationSender>();
            services.AddSingleton<INotificationSender>(Email);

            // Uploads stay in memory instead of App_Data.
            services.RemoveAll<IFileStorage>();
            services.AddSingleton<IFileStorage, InMemoryFileStorage>();

            // DOCX reading, filling and writing without DevExpress (no license needed in tests).
            services.RemoveAll<IDocumentRenderer>();
            services.AddSingleton<IDocumentRenderer, FakeDocumentRenderer>();

            services.AddControllers().AddApplicationPart(typeof(ProbeController).Assembly);
        });
    }

    /// <summary>Creates the schema once, seeds roles and templates, then whatever <paramref name="build"/> adds.</summary>
    public async Task<T> SeedAsync<T>(Func<AccountSeeder, T> build)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MyMassFutureDbContext>();
        if (!_created)
        {
            await db.Database.EnsureCreatedAsync();
            _created = true;
        }

        var seeder = new AccountSeeder(db);
        await seeder.SeedReferenceDataAsync();
        var result = build(seeder);
        await db.SaveChangesAsync();
        return result;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _connection.Dispose();
        }
    }
}

/// <summary>The same API with persona sign-in turned off.</summary>
public sealed class DemoOffApiFactory : AuthApiFactory
{
    protected override bool DemoEnabled => false;
}

/// <summary>The same API with <c>Auth:CrossSiteCookies</c> on (front ends and API on different sites).</summary>
public sealed class CrossSiteCookiesApiFactory : AuthApiFactory
{
    protected override bool CrossSiteCookies => true;
}

/// <summary>Keeps every email instead of writing it to the pickup folder.</summary>
public sealed class RecordingNotificationSender : INotificationSender
{
    private readonly List<EmailMessage> _sent = [];

    public IReadOnlyList<EmailMessage> Sent
    {
        get
        {
            lock (_sent)
            {
                return _sent.ToArray();
            }
        }
    }

    public Task<EmailSendResult> SendEmailAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        lock (_sent)
        {
            _sent.Add(message);
        }

        return Task.FromResult(EmailSendResult.Success());
    }
}
