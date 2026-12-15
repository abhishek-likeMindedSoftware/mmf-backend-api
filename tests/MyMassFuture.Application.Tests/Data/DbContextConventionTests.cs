using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Infrastructure.Data;

namespace MyMassFuture.Application.Tests.Data;

public class DbContextConventionTests
{
    [Fact]
    public async Task Insert_stamps_CreatedAt_and_CreatedById_from_the_caller_and_clock()
    {
        var staff = FakeCurrentUser.Staff("luis.ortega");
        using var db = new SqliteTestDb(currentUser: staff);
        var id = await AddProbeAsync(db);

        await using var read = db.NewContext();
        var probe = await read.Probes.SingleAsync(p => p.Id == id);

        probe.CreatedAt.Should().Be(db.Clock.UtcNow);
        probe.CreatedById.Should().Be(staff.UserId!.Value);
        probe.UpdatedAt.Should().BeNull();
        probe.UpdatedById.Should().BeNull();
    }

    [Fact]
    public async Task Insert_by_the_system_leaves_CreatedById_null()
    {
        using var db = new SqliteTestDb();
        var id = await AddProbeAsync(db);

        await using var read = db.NewContext();
        (await read.Probes.SingleAsync(p => p.Id == id)).CreatedById.Should().BeNull();
    }

    [Fact]
    public async Task Preview_token_is_stamped_with_the_staff_user_not_the_student()
    {
        var staffUserId = Guid.NewGuid();
        var preview = FakeCurrentUser.Student(Guid.NewGuid());
        preview.UserId = staffUserId;
        preview.IsPreview = true;
        using var db = new SqliteTestDb(currentUser: preview);
        var id = await AddProbeAsync(db);

        await using var read = db.NewContext();
        (await read.Probes.SingleAsync(p => p.Id == id)).CreatedById.Should().Be(staffUserId);
    }

    [Fact]
    public async Task Update_stamps_UpdatedAt_and_UpdatedById_and_keeps_the_created_fields()
    {
        var staff = FakeCurrentUser.Staff("luis.ortega");
        using var db = new SqliteTestDb(currentUser: staff);
        var id = await AddProbeAsync(db);
        var createdAt = db.Clock.UtcNow;

        db.Clock.Advance(TimeSpan.FromHours(2));
        var student = FakeCurrentUser.Student(Guid.NewGuid());
        db.CurrentUser = student;

        await using (var write = db.NewContext())
        {
            var probe = await write.Probes.SingleAsync(p => p.Id == id);
            probe.Name = "Changed";
            probe.CreatedById = Guid.NewGuid();
            probe.CreatedAt = DateTime.UtcNow.AddYears(-5);
            await write.SaveChangesAsync();
        }

        await using var read = db.NewContext();
        var saved = await read.Probes.SingleAsync(p => p.Id == id);
        saved.UpdatedAt.Should().Be(db.Clock.UtcNow);
        saved.UpdatedById.Should().Be(student.UserId!.Value);
        saved.CreatedAt.Should().Be(createdAt);
        saved.CreatedById.Should().Be(staff.UserId!.Value);
    }

    [Fact]
    public async Task Dates_are_read_back_as_UTC()
    {
        using var db = new SqliteTestDb();
        var id = await AddProbeAsync(db, dueAt: new DateTime(2027, 5, 1, 4, 0, 0, DateTimeKind.Utc));

        await using var read = db.NewContext();
        var probe = await read.Probes.SingleAsync(p => p.Id == id);

        probe.CreatedAt.Kind.Should().Be(DateTimeKind.Utc);
        probe.DueAt!.Value.Kind.Should().Be(DateTimeKind.Utc);
        probe.DueAt.Should().Be(new DateTime(2027, 5, 1, 4, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public void Enums_are_stored_as_strings_of_at_most_40_characters()
    {
        using var db = new SqliteTestDb();
        using var context = db.NewContext();
        var entity = context.Model.FindEntityType(typeof(ProbeEntity))!;

        foreach (var name in new[] { nameof(ProbeEntity.Status), nameof(ProbeEntity.PreviousStatus) })
        {
            var property = entity.FindProperty(name)!;
            property.GetProviderClrType().Should().Be(typeof(string), $"{name} is an enum");
            property.GetMaxLength().Should().Be(MyMassFutureDbContext.EnumMaxLength);
        }
    }

    [Fact]
    public async Task Enum_values_are_written_as_their_names()
    {
        using var db = new SqliteTestDb();
        var id = await AddProbeAsync(db);

        await using var read = db.NewContext();
        var stored = await read.Database
            .SqlQuery<string>($"SELECT Status AS Value FROM Probes WHERE Id = {id}")
            .SingleAsync();

        stored.Should().Be("Submitted");
    }

    [Fact]
    public void Audit_user_columns_are_nullable_ids_without_foreign_keys()
    {
        using var db = new SqliteTestDb();
        using var context = db.NewContext();
        var entity = context.Model.FindEntityType(typeof(ProbeEntity))!;

        foreach (var name in new[] { "CreatedById", "UpdatedById" })
        {
            var property = entity.FindProperty(name)!;
            property.ClrType.Should().Be(typeof(Guid?));
            property.IsNullable.Should().BeTrue();
            property.IsForeignKey().Should().BeFalse();
        }
    }

    private static async Task<Guid> AddProbeAsync(SqliteTestDb db, DateTime? dueAt = null)
    {
        await using var context = db.NewContext();
        var probe = new ProbeEntity { Name = "Probe", Status = ProbeStatus.Submitted, DueAt = dueAt };
        context.Probes.Add(probe);
        await context.SaveChangesAsync();
        return probe.Id;
    }
}
