using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Auditing;
using MyMassFuture.Infrastructure.Data;

namespace MyMassFuture.Application.Tests.Data;

/// <summary>Model-wide rules from 02-data-model.md, checked on the real model so a new entity cannot skip them.</summary>
public class ModelTests
{
    /// <summary>Unbounded text columns allowed by 02-data-model.md (type <c>text</c>). Everything else has a length.</summary>
    private static readonly HashSet<string> TextColumns =
    [
        "Institution.Overview", "Institution.Highlights", "ContentBlock.BodyMarkdown", "AcknowledgmentTemplate.Text",
        "ConsentTemplate.Text", "EmailTemplate.BodyHtml", "Notification.Body", "Message.Body",
    ];

    /// <summary>The only cascade deletes: repeatable entry answers and the many-to-many join rows.</summary>
    private static readonly HashSet<string> CascadeForeignKeys =
    [
        "ProfileAnswer.SectionEntryId", "StudentInterestAreas.InterestAreasId", "StudentInterestAreas.StudentPreferenceId",
        "MessageAttachments.AttachmentsId", "MessageAttachments.MessageId",
    ];

    [Fact]
    public void The_migrations_match_the_model()
    {
        var options = new DbContextOptionsBuilder<MyMassFutureDbContext>()
            .UseSqlServer("Server=(localdb)\\unused;Database=unused") // never opened
            .Options;
        using var context = new MyMassFutureDbContext(options, new FakeCurrentUser(), new FakeClock(DateTime.UtcNow), new AuditContext());

        context.Database.HasPendingModelChanges().Should().BeFalse("run `dotnet ef migrations add <TaskName>` after changing the model");
    }

    [Fact]
    public void Every_entity_inherits_BaseEntity_and_its_table_is_the_plural_DbSet_name()
    {
        using var context = NewModelContext();
        var dbSets = typeof(MyMassFutureDbContext).GetProperties()
            .Where(p => p.PropertyType.IsGenericType && p.PropertyType.GetGenericTypeDefinition() == typeof(DbSet<>))
            .ToDictionary(p => p.PropertyType.GetGenericArguments()[0], p => p.Name);

        foreach (var entityType in DomainEntityTypes(context))
        {
            entityType.ClrType.Should().BeAssignableTo<BaseEntity>();
            dbSets.Should().ContainKey(entityType.ClrType, $"{entityType.ClrType.Name} needs a DbSet");
            entityType.GetTableName().Should().Be(dbSets[entityType.ClrType]);
        }
    }

    [Fact]
    public void Every_string_column_has_a_length_unless_it_is_text_or_json()
    {
        using var context = NewModelContext();

        var unbounded = DomainEntityTypes(context)
            .SelectMany(t => t.GetProperties().Select(p => (Type: t, Property: p)))
            .Where(x => x.Property.ClrType == typeof(string) && x.Property.GetMaxLength() is null)
            .Where(x => x.Property.FindAnnotation("Mmf:Json") is null)
            .Select(x => $"{x.Type.ClrType.Name}.{x.Property.Name}")
            .ToList();

        unbounded.Should().BeEquivalentTo(TextColumns);
    }

    [Fact]
    public void Json_columns_have_an_ISJSON_check()
    {
        using var context = NewModelContext();
        // Check constraints live only in the design-time model.
        var model = context.GetService<IDesignTimeModel>().Model;

        var jsonColumns = 0;

        foreach (var entityType in model.GetEntityTypes().Where(t => !t.HasSharedClrType))
        {
            foreach (var property in entityType.GetProperties().Where(p => p.FindAnnotation("Mmf:Json") is not null))
            {
                jsonColumns++;
                entityType.GetCheckConstraints().Should().Contain(
                    c => c.Sql == $"ISJSON([{property.GetColumnName()}]) = 1",
                    $"{entityType.ClrType.Name}.{property.Name} is a JSON column");
            }
        }

        jsonColumns.Should().Be(11, "02-data-model.md has eleven JSON columns");
    }

    [Fact]
    public void Deletes_are_restricted_except_owned_rows()
    {
        using var context = NewModelContext();

        var cascades = context.Model.GetEntityTypes()
            .SelectMany(t => t.GetForeignKeys())
            .Where(fk => fk.DeleteBehavior == DeleteBehavior.Cascade)
            .Select(fk => $"{(fk.DeclaringEntityType.HasSharedClrType ? fk.DeclaringEntityType.Name : fk.DeclaringEntityType.ClrType.Name)}.{fk.Properties.Single().Name}")
            .ToList();

        cascades.Should().BeEquivalentTo(CascadeForeignKeys);
    }

    [Fact]
    public void User_columns_on_every_entity_are_ids_without_foreign_keys()
    {
        using var context = NewModelContext();

        foreach (var entityType in DomainEntityTypes(context))
        {
            foreach (var name in new[] { nameof(BaseEntity.CreatedById), nameof(BaseEntity.UpdatedById) })
            {
                var property = entityType.FindProperty(name)!;
                property.IsNullable.Should().BeTrue();
                property.IsForeignKey().Should().BeFalse($"{entityType.ClrType.Name}.{name} has no foreign key");
            }
        }
    }

    private static TestDbContext NewModelContext() => new SqliteTestDb().NewContext();

    private static IEnumerable<IEntityType> DomainEntityTypes(DbContext context) =>
        context.Model.GetEntityTypes().Where(t => !t.HasSharedClrType && t.ClrType != typeof(ProbeEntity));
}
