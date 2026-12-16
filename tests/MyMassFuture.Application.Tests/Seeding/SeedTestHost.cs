using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Infrastructure.Seeding;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.TestSupport;

namespace MyMassFuture.Application.Tests.Seeding;

/// <summary>
/// Builds a <see cref="DatabaseSeeder"/> over a test context. The CSVs come from the repository's Documents/seed; the document
/// template files are written by <see cref="FakeDocumentRenderer"/>, so seeding needs no DevExpress license.
/// </summary>
internal static class SeedTestHost
{
    /// <summary>A test-only demo password that meets the password rule.</summary>
    public const string DemoPassword = "Seed-test-password-7";

    public static readonly PasswordHasher<AppUser> Hasher = new();

    /// <summary>The demo claims and deliveries are off unless a test asks for them, so the colleges start without channels or claims. Generated students get accounts here so the claims, corrections and work items have linked students to build on.</summary>
    public static SeedSettings Settings(bool enabled = true, string? demoPassword = DemoPassword, string? dataDirectory = null, bool demoDeliveries = false, bool generatedStudentAccounts = true) =>
        new()
        {
            Enabled = enabled, DemoPassword = demoPassword, DataDirectory = dataDirectory, DemoDeliveries = demoDeliveries,
            GeneratedStudentAccounts = generatedStudentAccounts,
        };

    public static DatabaseSeeder Seeder(
        MyMassFutureDbContext db,
        IAuditContext auditContext,
        IClock clock,
        SeedSettings settings,
        string environmentName = "Development") =>
        new(db, auditContext, Hasher, clock, new InMemoryFileStorage(), new FakeDocumentRenderer(), new TestHostEnvironment(environmentName),
            Options.Create(settings), NullLogger<DatabaseSeeder>.Instance);

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public TestHostEnvironment(string environmentName)
        {
            EnvironmentName = environmentName;
        }

        public string EnvironmentName { get; set; }

        public string ApplicationName { get; set; } = "MyMassFuture.Tests";

        // The test output folder sits inside the repository, so the seeder finds Documents/seed above it.
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
