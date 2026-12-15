using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Auditing;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.TestSupport;

namespace MyMassFuture.Application.Tests.Data;

/// <summary>
/// An open SQLite in-memory database for service tests. The connection stays open for the test's life,
/// so the schema survives across contexts. Use <see cref="NewContext"/> for each unit of work.
/// </summary>
public sealed class SqliteTestDb : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<MyMassFutureDbContext> _options;

    public SqliteTestDb(FakeClock? clock = null, FakeCurrentUser? currentUser = null)
    {
        Clock = clock ?? new FakeClock(new DateTime(2027, 3, 14, 15, 0, 0, DateTimeKind.Utc));
        CurrentUser = currentUser ?? new FakeCurrentUser();

        _connection = SqliteTestConnection.OpenInMemory();
        _options = new DbContextOptionsBuilder<MyMassFutureDbContext>().UseSqlite(_connection).Options;

        using var context = NewContext();
        context.Database.EnsureCreated();
    }

    public FakeClock Clock { get; }

    public FakeCurrentUser CurrentUser { get; set; }

    /// <summary>The audit context of the next <see cref="NewContext"/>; set a reason or actions before saving.</summary>
    public AuditContext AuditContext { get; set; } = new();

    public TestDbContext NewContext() => new(_options, CurrentUser, Clock, AuditContext);

    public void Dispose() => _connection.Dispose();
}

/// <summary>
/// The real DbContext with the full domain model, plus a probe entity for the convention tests.
/// </summary>
public sealed class TestDbContext : MyMassFutureDbContext
{
    public TestDbContext(DbContextOptions<MyMassFutureDbContext> options, ICurrentUser currentUser, IClock clock, IAuditContext auditContext)
        : base(options, currentUser, clock, auditContext)
    {
    }

    public DbSet<ProbeEntity> Probes => Set<ProbeEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ProbeEntity>().Property(p => p.Name).HasMaxLength(50);

        // Last, so the base conventions (audit columns, enums as strings) see the probe entity.
        base.OnModelCreating(modelBuilder);
    }
}

public enum ProbeStatus
{
    Draft,
    Submitted,
}

public sealed class ProbeEntity : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public ProbeStatus Status { get; set; }
    public ProbeStatus? PreviousStatus { get; set; }
    public DateTime? DueAt { get; set; }
}
