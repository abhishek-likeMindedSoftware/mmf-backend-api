using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Auditing;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Data.SqlServer;

/// <summary>
/// The Initial migration on a real SQL Server: it applies, AuditLog is insert-only in the database, and the
/// null-aware unique indexes hold. Uses a throwaway database that is dropped afterwards.
/// </summary>
public sealed class SqlServerDatabaseTests : IAsyncLifetime
{
    private readonly DbContextOptions<MyMassFutureDbContext> _options;
    private readonly bool _enabled;

    public SqlServerDatabaseTests()
    {
        var server = Environment.GetEnvironmentVariable(SqlServerFactAttribute.ConnectionVariable);
        _enabled = !string.IsNullOrWhiteSpace(server);
        var connection = new SqlConnectionStringBuilder(_enabled ? server : "Server=unused")
        {
            InitialCatalog = $"MyMassFuture_Test_{Guid.NewGuid():N}",
        };
        _options = new DbContextOptionsBuilder<MyMassFutureDbContext>().UseSqlServer(connection.ConnectionString).Options;
    }

    public async Task InitializeAsync()
    {
        if (_enabled)
        {
            await using var context = NewContext();
            await context.Database.MigrateAsync();
        }
    }

    public async Task DisposeAsync()
    {
        if (_enabled)
        {
            await using var context = NewContext();
            await context.Database.EnsureDeletedAsync();
        }
    }

    [SqlServerFact]
    public async Task The_Initial_migration_creates_every_table_and_the_audit_trigger()
    {
        await using var context = NewContext();

        var tables = await context.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM sys.tables WHERE name <> '__EFMigrationsHistory'")
            .SingleAsync();
        var triggers = await context.Database
            .SqlQuery<string>($"SELECT name AS Value FROM sys.triggers")
            .ToListAsync();

        tables.Should().Be(context.Model.GetEntityTypes().Count());
        triggers.Should().Contain("TR_AuditLogs_InsertOnly");
    }

    [SqlServerFact]
    public async Task AuditLog_rejects_bulk_updates_and_deletes_in_the_database()
    {
        await using var context = NewContext();
        context.InterestAreas.Add(new InterestArea { Code = "STEM", Name = "STEM" });
        await context.SaveChangesAsync();

        var update = () => context.AuditLogs.ExecuteUpdateAsync(s => s.SetProperty(a => a.Reason, "Rewritten"));
        var delete = () => context.AuditLogs.ExecuteDeleteAsync();

        await update.Should().ThrowAsync<SqlException>().WithMessage("*insert-only*");
        await delete.Should().ThrowAsync<SqlException>().WithMessage("*insert-only*");
        (await context.AuditLogs.CountAsync()).Should().Be(1);
    }

    [SqlServerFact]
    public async Task Only_one_default_profile_template_is_published_per_purpose_and_audience()
    {
        await using var context = NewContext();
        context.ProfileTemplates.Add(PublishedDefault("student_profile"));
        await context.SaveChangesAsync();

        // Term and institution are both null: SQL Server treats them as equal in this unique index.
        context.ProfileTemplates.Add(PublishedDefault("student_profile_copy"));
        var save = () => context.SaveChangesAsync();

        await save.Should().ThrowAsync<DbUpdateException>();
    }

    [SqlServerFact]
    public async Task A_person_has_one_profile_answer_per_question()
    {
        await using var context = NewContext();
        var graph = await TestGraph.CreateAsync(context);
        var question = new ProfileQuestion { QuestionKey = "first_generation", Label = "First in your family", FieldType = ProfileFieldType.YesNo };
        context.ProfileQuestions.Add(question);
        context.ProfileAnswers.Add(Answer(question, graph.Student.Id));
        await context.SaveChangesAsync();

        context.ProfileAnswers.Add(Answer(question, graph.Student.Id));
        var save = () => context.SaveChangesAsync();

        await save.Should().ThrowAsync<DbUpdateException>();
    }

    private MyMassFutureDbContext NewContext() =>
        new(_options, new FakeCurrentUser(), new FakeClock(new DateTime(2027, 3, 14, 15, 0, 0, DateTimeKind.Utc)), new AuditContext());

    private static ProfileTemplate PublishedDefault(string code) => new()
    {
        Code = code,
        Name = "Student profile",
        Purpose = ProfileTemplatePurpose.Profile,
        Audience = ProfileAudience.Student,
        Status = PublishStatus.Published,
    };

    private static ProfileAnswer Answer(ProfileQuestion question, Guid studentId) => new()
    {
        Question = question,
        StudentId = studentId,
        ValueBool = true,
        AnsweredAt = new DateTime(2027, 3, 14, 15, 0, 0, DateTimeKind.Utc),
    };
}
