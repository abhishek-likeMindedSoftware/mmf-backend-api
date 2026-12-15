using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Data;

/// <summary>Nothing is hard deleted: removing an entity soft deletes it (02-data-model.md, BaseEntity).</summary>
public class SoftDeleteTests
{
    [Fact]
    public async Task Removing_keeps_the_row_marked_deleted_with_who_and_when_and_hides_it()
    {
        var staff = FakeCurrentUser.Staff("erin.walsh", RoleConstants.ProgramAdministrator);
        using var db = new SqliteTestDb(currentUser: staff);
        var id = await AddAreaAsync(db, "STEM");

        await using (var delete = db.NewContext())
        {
            delete.InterestAreas.Remove(await delete.InterestAreas.SingleAsync(a => a.Id == id));
            await delete.SaveChangesAsync();
        }

        await using var read = db.NewContext();
        (await read.InterestAreas.AnyAsync(a => a.Id == id)).Should().BeFalse();
        var row = await read.InterestAreas.IgnoreQueryFilters().AsNoTracking().SingleAsync(a => a.Id == id);
        row.IsDeleted.Should().BeTrue();
        row.DeletedAt.Should().Be(db.Clock.UtcNow);
        row.DeletedById.Should().Be(staff.UserId);
        (await read.AuditLogs.AsNoTracking().Where(a => a.EntityId == id).Select(a => a.Action).ToListAsync())
            .Should().Equal("InterestArea.Created", "InterestArea.Deleted");
    }

    [Fact]
    public async Task A_deleted_row_does_not_block_a_new_one_with_the_same_unique_values()
    {
        using var db = new SqliteTestDb();
        var id = await AddAreaAsync(db, "STEM");
        await using (var delete = db.NewContext())
        {
            delete.InterestAreas.Remove(await delete.InterestAreas.SingleAsync(a => a.Id == id));
            await delete.SaveChangesAsync();
        }

        var again = () => AddAreaAsync(db, "STEM");

        await again.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Removing_a_principal_soft_deletes_its_cascade_children_even_when_they_are_not_loaded()
    {
        using var db = new SqliteTestDb();
        Guid entryId;
        await using (var create = db.NewContext())
        {
            var graph = await TestGraph.CreateAsync(create);
            var section = new ProfileSection { SectionKey = "siblings_in_college", Title = "Siblings", IsRepeatable = true };
            var question = new ProfileQuestion { QuestionKey = "sibling_college", Label = "College", FieldType = ProfileFieldType.ShortText };
            var entry = new ProfileSectionEntry { Section = section, StudentId = graph.Student.Id };
            entry.Answers.Add(new ProfileAnswer { Question = question, StudentId = graph.Student.Id, ValueText = "Salem State", AnsweredAt = db.Clock.UtcNow });
            create.ProfileSectionEntries.Add(entry);
            await create.SaveChangesAsync();
            entryId = entry.Id;
        }

        await using (var delete = db.NewContext())
        {
            delete.ProfileSectionEntries.Remove(await delete.ProfileSectionEntries.SingleAsync(e => e.Id == entryId));
            await delete.SaveChangesAsync();
        }

        await using var read = db.NewContext();
        (await read.ProfileAnswers.CountAsync()).Should().Be(0);
        (await read.ProfileAnswers.IgnoreQueryFilters().AsNoTracking().SingleAsync()).IsDeleted.Should().BeTrue();
        (await read.ProfileSectionEntries.IgnoreQueryFilters().AsNoTracking().SingleAsync(e => e.Id == entryId)).IsDeleted.Should().BeTrue();
    }

    [Fact]
    public void Every_entity_hides_deleted_rows_and_every_unique_index_ignores_them()
    {
        using var db = new SqliteTestDb();
        using var context = db.NewContext();
        var entityTypes = context.Model.GetEntityTypes()
            .Where(t => typeof(BaseEntity).IsAssignableFrom(t.ClrType))
            .ToList();

        entityTypes.Where(t => t.BaseType is null && t.GetQueryFilter() is null).Select(t => t.ClrType.Name)
            .Should().BeEmpty();
        entityTypes.SelectMany(t => t.GetDeclaredIndexes()).Where(i => i.IsUnique)
            .Where(i => i.GetFilter()?.Contains(MyMassFutureDbContext.NotDeletedFilter, StringComparison.Ordinal) != true)
            .Select(i => i.GetDatabaseName())
            .Should().BeEmpty();
    }

    private static async Task<Guid> AddAreaAsync(SqliteTestDb db, string code)
    {
        await using var context = db.NewContext();
        var area = new InterestArea { Code = code, Name = code };
        context.InterestAreas.Add(area);
        await context.SaveChangesAsync();
        return area.Id;
    }
}
