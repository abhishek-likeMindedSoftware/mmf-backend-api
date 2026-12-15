using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Auditing;

namespace MyMassFuture.Application.Tests.Data;

/// <summary>The automatic audit trail written by the DbContext (03-business-rules.md section 11).</summary>
public class AuditLogTests
{
    [Fact]
    public async Task Creating_an_entity_writes_one_Created_row_with_the_actor()
    {
        var staff = FakeCurrentUser.Staff("luis.ortega");
        staff.CorrelationId = "req-123";
        using var db = new SqliteTestDb(currentUser: staff);
        await using var context = db.NewContext();
        var graph = await TestGraph.CreateAsync(context);

        var row = await context.AuditLogs.AsNoTracking().SingleAsync(a => a.EntityId == graph.Student.Id);

        row.Action.Should().Be("Student.Created");
        row.EntityName.Should().Be(nameof(Student));
        row.FieldName.Should().BeNull();
        row.ActorType.Should().Be(staff.ActorType);
        row.ActorId.Should().Be("staff:luis.ortega");
        row.ActorUserId.Should().Be(staff.UserId);
        row.OccurredAt.Should().Be(db.Clock.UtcNow);
        row.CorrelationId.Should().Be("req-123");
    }

    [Fact]
    public async Task Updating_writes_one_row_per_changed_field_with_old_and_new_values()
    {
        using var db = new SqliteTestDb();
        var studentId = await CreateStudentAsync(db);

        await using (var write = db.NewContext())
        {
            var student = await write.Students.SingleAsync(s => s.Id == studentId);
            student.PreferredName = "May";
            student.SmsOptIn = true;
            await write.SaveChangesAsync();
        }

        await using var read = db.NewContext();
        var rows = await read.AuditLogs.AsNoTracking()
            .Where(a => a.EntityId == studentId && a.Action == "Student.Updated")
            .ToListAsync();

        rows.Select(r => (r.FieldName, r.OldValue, r.NewValue)).Should().BeEquivalentTo(
        [
            ((string?)nameof(Student.PreferredName), (string?)null, (string?)"May"),
            (nameof(Student.SmsOptIn), "false", "true"),
        ]);
    }

    [Fact]
    public async Task Sasid_keeps_only_the_last_four_and_date_of_birth_only_the_year()
    {
        using var db = new SqliteTestDb();
        var studentId = await CreateStudentAsync(db);

        await using (var write = db.NewContext())
        {
            var student = await write.Students.SingleAsync(s => s.Id == studentId);
            student.Sasid = "1099998888";
            student.DateOfBirth = new DateOnly(2008, 12, 31);
            await write.SaveChangesAsync();
        }

        await using var read = db.NewContext();
        var rows = await read.AuditLogs.AsNoTracking().Where(a => a.EntityId == studentId && a.FieldName != null).ToListAsync();

        var sasid = rows.Single(r => r.FieldName == nameof(Student.Sasid));
        sasid.OldValue.Should().Be("******5678");
        sasid.NewValue.Should().Be("******8888");
        var dateOfBirth = rows.Single(r => r.FieldName == nameof(Student.DateOfBirth));
        dateOfBirth.OldValue.Should().Be("2009");
        dateOfBirth.NewValue.Should().Be("2008");
    }

    [Fact]
    public async Task Secrets_never_reach_the_audit_trail()
    {
        using var db = new SqliteTestDb();
        Guid userId;
        await using (var create = db.NewContext())
        {
            var user = new AppUser { UserName = "maya@example.org", Email = "maya@example.org", PasswordHash = "hash-1", DisplayName = "Maya" };
            create.AppUsers.Add(user);
            create.RefreshTokens.Add(new RefreshToken { User = user, TokenHash = "token-hash", App = "portal", ExpiresAt = db.Clock.UtcNow.AddDays(7) });
            await create.SaveChangesAsync();
            userId = user.Id;
        }

        await using (var write = db.NewContext())
        {
            var user = await write.AppUsers.SingleAsync(u => u.Id == userId);
            user.PasswordHash = "hash-2";
            user.DisplayName = "Maya S.";
            await write.SaveChangesAsync();
        }

        await using var read = db.NewContext();
        var rows = await read.AuditLogs.AsNoTracking().ToListAsync();

        rows.Should().NotContain(r => r.FieldName == nameof(AppUser.PasswordHash));
        rows.Should().NotContain(r => r.EntityName == nameof(RefreshToken));
        rows.Should().NotContain(r => (r.OldValue ?? string.Empty).Contains("hash") || (r.NewValue ?? string.Empty).Contains("hash"));
        rows.Should().ContainSingle(r => r.FieldName == nameof(AppUser.DisplayName) && r.NewValue == "Maya S.");
    }

    [Fact]
    public async Task Deleting_writes_a_Deleted_row()
    {
        using var db = new SqliteTestDb();
        Guid id;
        await using (var create = db.NewContext())
        {
            var area = new InterestArea { Code = "STEM", Name = "STEM" };
            create.InterestAreas.Add(area);
            await create.SaveChangesAsync();
            id = area.Id;
        }

        await using (var delete = db.NewContext())
        {
            delete.InterestAreas.Remove(await delete.InterestAreas.SingleAsync(a => a.Id == id));
            await delete.SaveChangesAsync();
        }

        await using var read = db.NewContext();
        (await read.AuditLogs.AsNoTracking().Where(a => a.EntityId == id).Select(a => a.Action).ToListAsync())
            .Should().Equal("InterestArea.Created", "InterestArea.Deleted");
    }

    [Fact]
    public async Task The_staff_reason_and_explicit_actions_are_saved_with_the_change_then_cleared()
    {
        var staff = FakeCurrentUser.Staff("luis.ortega");
        using var db = new SqliteTestDb(currentUser: staff);
        var studentId = await CreateStudentAsync(db);

        db.AuditContext = new AuditContext { Reason = "Student called to confirm the new number." };
        db.AuditContext.AddAction("Staff.ContactUpdated", nameof(Student), studentId);
        await using (var write = db.NewContext())
        {
            var student = await write.Students.SingleAsync(s => s.Id == studentId);
            student.MobilePhone = "+19785550142";
            await write.SaveChangesAsync();
        }

        await using var read = db.NewContext();
        var rows = await read.AuditLogs.AsNoTracking()
            .Where(a => a.EntityId == studentId && a.Action != "Student.Created")
            .ToListAsync();

        rows.Select(r => r.Action).Should().BeEquivalentTo(["Student.Updated", "Staff.ContactUpdated"]);
        rows.Should().OnlyContain(r => r.Reason == "Student called to confirm the new number.");
        db.AuditContext.Reason.Should().BeNull();
        db.AuditContext.PendingActions.Should().BeEmpty();
    }

    [Fact]
    public async Task Audit_rows_cannot_be_changed_or_deleted()
    {
        using var db = new SqliteTestDb();
        await CreateStudentAsync(db);

        await using (var update = db.NewContext())
        {
            var row = await update.AuditLogs.FirstAsync();
            row.Reason = "Rewritten";
            var save = () => update.SaveChangesAsync();
            await save.Should().ThrowAsync<InvalidOperationException>().WithMessage("*insert-only*");
        }

        await using var delete = db.NewContext();
        delete.AuditLogs.Remove(await delete.AuditLogs.FirstAsync());
        var deleteSave = () => delete.SaveChangesAsync();
        await deleteSave.Should().ThrowAsync<InvalidOperationException>().WithMessage("*insert-only*");
    }

    [Fact]
    public async Task System_changes_share_one_correlation_id_per_unit_of_work()
    {
        using var db = new SqliteTestDb();
        await using var context = db.NewContext();
        var graph = await TestGraph.CreateAsync(context);

        var ids = await context.AuditLogs.AsNoTracking().Select(a => a.CorrelationId).Distinct().ToListAsync();

        ids.Should().ContainSingle().Which.Should().NotBeNullOrWhiteSpace();
        (await context.AuditLogs.AsNoTracking().Where(a => a.EntityId == graph.Student.Id).SingleAsync()).ActorId.Should().Be("system");
    }

    private static async Task<Guid> CreateStudentAsync(SqliteTestDb db)
    {
        await using var context = db.NewContext();
        var graph = await TestGraph.CreateAsync(context);
        return graph.Student.Id;
    }
}
