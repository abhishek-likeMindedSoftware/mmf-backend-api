using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Data.Configurations;

/// <summary>Small helpers shared by the entity configurations, so each rule is written once.</summary>
internal static class ConfigurationExtensions
{
    /// <summary>Marks a property as a JSON column; the DbContext maps it to nvarchar(max) with an <c>ISJSON</c> check.</summary>
    public const string JsonAnnotation = "Mmf:Json";

    /// <summary>Keeps a cascade delete that the DbContext would otherwise turn into Restrict.</summary>
    public const string KeepCascadeAnnotation = "Mmf:KeepCascade";

    public static PropertyBuilder<TProperty> IsJson<TProperty>(this PropertyBuilder<TProperty> property) =>
        property.HasAnnotation(JsonAnnotation, true);

    /// <summary>Deletes the dependents with the principal. Only for rows owned outright (02-data-model.md says so).</summary>
    public static ReferenceCollectionBuilder<TPrincipal, TDependent> CascadeOnDelete<TPrincipal, TDependent>(
        this ReferenceCollectionBuilder<TPrincipal, TDependent> relationship)
        where TPrincipal : class
        where TDependent : class
    {
        relationship.OnDelete(DeleteBehavior.Cascade);
        relationship.Metadata.SetAnnotation(KeepCascadeAnnotation, true);
        return relationship;
    }

    /// <summary>Exactly one of two nullable owner columns is set (Student or Guardian).</summary>
    public static EntityTypeBuilder<TEntity> HasExactlyOneOf<TEntity>(
        this EntityTypeBuilder<TEntity> builder, string constraintName, string first, string second)
        where TEntity : class =>
        builder.ToTable(t => t.HasCheckConstraint(
            constraintName,
            $"([{first}] IS NOT NULL AND [{second}] IS NULL) OR ([{first}] IS NULL AND [{second}] IS NOT NULL)"));

    /// <summary>The SQL literal for an enum stored as its name, for index filters.</summary>
    public static string Sql<TEnum>(TEnum value)
        where TEnum : struct, Enum => $"'{value}'";

    /// <summary>The shared version columns (<c>VersionedContent</c>) plus one Draft and one Published row per key.</summary>
    public static void ConfigureVersioned<TEntity>(this EntityTypeBuilder<TEntity> builder, string indexPrefix, params string[] keyColumns)
        where TEntity : Core.Entities.VersionedContent
    {
        builder.Property(e => e.PublishedByUserName).HasMaxLength(100);
        // Named indexes: the same columns carry three different unique rules.
        builder.HasIndex([.. keyColumns, nameof(Core.Entities.VersionedContent.Version)], $"UX_{indexPrefix}_Version").IsUnique();
        builder.HasIndex(keyColumns, $"UX_{indexPrefix}_Published").IsUnique()
            .HasFilter($"[Status] = {Sql(PublishStatus.Published)}");
        builder.HasIndex(keyColumns, $"UX_{indexPrefix}_Draft").IsUnique()
            .HasFilter($"[Status] = {Sql(PublishStatus.Draft)}");
    }

    internal static bool IsJson(this IReadOnlyProperty property) =>
        property.FindAnnotation(JsonAnnotation)?.Value is true;
}
