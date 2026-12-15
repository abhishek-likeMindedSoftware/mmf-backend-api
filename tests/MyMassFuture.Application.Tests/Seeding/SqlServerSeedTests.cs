using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Tests.Data.SqlServer;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Infrastructure.Auditing;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Infrastructure.Seeding;

namespace MyMassFuture.Application.Tests.Seeding;

/// <summary>
/// The demo data seed on a real SQL Server: it fits every column length, unique index and check constraint of the
/// migrations, and it refuses a database with pending migrations. Uses throwaway databases that are dropped afterwards.
/// </summary>
public sealed class SqlServerSeedTests : IAsyncLifetime
{
    private readonly string? _server = Environment.GetEnvironmentVariable(SqlServerFactAttribute.ConnectionVariable);
    private readonly string _database = $"MyMassFuture_Test_{Guid.NewGuid():N}";
    private readonly FakeClock _clock = new(new DateTime(2026, 12, 14, 15, 0, 0, DateTimeKind.Utc));

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (!string.IsNullOrWhiteSpace(_server))
        {
            await using var context = NewContext(out _);
            await context.Database.EnsureDeletedAsync();
        }
    }

    [SqlServerFact]
    public async Task Loads_into_a_migrated_database()
    {
        await using (var migrate = NewContext(out _))
        {
            await migrate.Database.MigrateAsync();
        }

        await using var context = NewContext(out var auditContext);
        (await SeedTestHost.Seeder(context, auditContext, _clock, SeedTestHost.Settings()).SeedAsync()).Should().Be(SeedOutcome.Seeded);

        (await context.Students.CountAsync()).Should().Be(StudentSeed.TotalStudents);
        (await context.Institutions.CountAsync()).Should().Be(28);
    }

    [SqlServerFact]
    public async Task Refuses_a_database_with_pending_migrations()
    {
        await using var context = NewContext(out var auditContext);

        (await SeedTestHost.Seeder(context, auditContext, _clock, SeedTestHost.Settings()).SeedAsync())
            .Should().Be(SeedOutcome.PendingMigrations);
        (await context.Database.CanConnectAsync()).Should().BeFalse("the seed never creates the database");
    }

    private MyMassFutureDbContext NewContext(out AuditContext auditContext)
    {
        var connection = new SqlConnectionStringBuilder(_server ?? "Server=unused") { InitialCatalog = _database };
        var options = new DbContextOptionsBuilder<MyMassFutureDbContext>().UseSqlServer(connection.ConnectionString).Options;
        auditContext = new AuditContext();
        return new MyMassFutureDbContext(options, new FakeCurrentUser(), _clock, auditContext);
    }
}
