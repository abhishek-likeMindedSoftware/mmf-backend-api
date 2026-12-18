using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyMassFuture.Core.Entities;

namespace MyMassFuture.Infrastructure.Data.Configurations;

// 02-data-model.md section 10: data intake and operations.

internal sealed class DataSourceConfiguration : IEntityTypeConfiguration<DataSource>
{
    public void Configure(EntityTypeBuilder<DataSource> builder)
    {
        builder.Property(e => e.Name).HasMaxLength(100);
        builder.Property(e => e.Schedule).HasMaxLength(60);
    }
}

internal sealed class DataSourceRunConfiguration : IEntityTypeConfiguration<DataSourceRun>
{
    public void Configure(EntityTypeBuilder<DataSourceRun> builder)
    {
        builder.Property(e => e.Message).HasMaxLength(500);
        builder.Property(e => e.TriggeredByUserName).HasMaxLength(100);
        builder.HasOne(e => e.DataSource).WithMany(d => d.Runs).HasForeignKey(e => e.DataSourceId);
        builder.HasIndex(e => new { e.DataSourceId, e.StartedAt });
    }
}

internal sealed class FieldMappingConfiguration : IEntityTypeConfiguration<FieldMapping>
{
    public void Configure(EntityTypeBuilder<FieldMapping> builder)
    {
        builder.Property(e => e.SourceField).HasMaxLength(60);
        builder.Property(e => e.TargetEntity).HasMaxLength(60);
        builder.Property(e => e.TargetField).HasMaxLength(60);
        builder.HasOne(e => e.DataSource).WithMany(d => d.FieldMappings).HasForeignKey(e => e.DataSourceId);
    }
}

internal sealed class OfferFileConfiguration : IEntityTypeConfiguration<OfferFile>
{
    public void Configure(EntityTypeBuilder<OfferFile> builder)
    {
        builder.Property(e => e.FileName).HasMaxLength(200);
        builder.Property(e => e.StorageKey).HasMaxLength(300);
        builder.Property(e => e.UploadedByUserName).HasMaxLength(100);
        builder.HasOne(e => e.Term).WithMany().HasForeignKey(e => e.TermId);
        builder.HasIndex(e => new { e.TermId, e.Version }).IsUnique();

        // One current file per term.
        builder.HasIndex(e => e.TermId, "UX_OfferFiles_Term_Current").IsUnique().HasFilter("[IsCurrent] = 1");
    }
}

internal sealed class OfferFileRecordConfiguration : IEntityTypeConfiguration<OfferFileRecord>
{
    public void Configure(EntityTypeBuilder<OfferFileRecord> builder)
    {
        builder.Property(e => e.RawData).IsJson();
        builder.Property(e => e.Sasid).HasMaxLength(10);
        builder.Property(e => e.InstitutionCode).HasMaxLength(20);
        builder.Property(e => e.ProgramCode).HasMaxLength(30);
        builder.Property(e => e.OfferType).HasMaxLength(30);
        builder.Property(e => e.ErrorMessages).HasMaxLength(1000);

        builder.HasOne(e => e.OfferFile).WithMany(f => f.Records).HasForeignKey(e => e.OfferFileId);
        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);
        builder.HasOne(e => e.Offer).WithMany().HasForeignKey(e => e.OfferId);

        builder.HasIndex(e => new { e.OfferFileId, e.RowNumber }).IsUnique();
        builder.HasIndex(e => new { e.OfferFileId, e.Status });
    }
}

internal sealed class WorkQueueItemConfiguration : IEntityTypeConfiguration<WorkQueueItem>
{
    public void Configure(EntityTypeBuilder<WorkQueueItem> builder)
    {
        builder.Property(e => e.Number).HasMaxLength(10);
        builder.Property(e => e.RelatedEntityName).HasMaxLength(60);
        builder.Property(e => e.Summary).HasMaxLength(300);
        builder.Property(e => e.ResolutionNote).HasMaxLength(1000);
        builder.Property(e => e.ResolvedByUserName).HasMaxLength(100);

        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);
        builder.HasOne(e => e.AssignedTo).WithMany().HasForeignKey(e => e.AssignedToId);

        builder.HasIndex(e => e.Number).IsUnique();
        builder.HasIndex(e => new { e.Status, e.Type, e.DueDate });
    }
}

internal sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    /// <summary>Created by the Initial migration; rejects UPDATE and DELETE in the database.</summary>
    public const string InsertOnlyTrigger = "TR_AuditLogs_InsertOnly";

    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        // Declared so EF Core does not use OUTPUT clauses, which SQL Server forbids on tables with triggers.
        builder.ToTable(t => t.HasTrigger(InsertOnlyTrigger));

        builder.Property(e => e.ActorId).HasMaxLength(100);
        builder.Property(e => e.Action).HasMaxLength(60);
        builder.Property(e => e.EntityName).HasMaxLength(60);
        builder.Property(e => e.FieldName).HasMaxLength(60);
        builder.Property(e => e.OldValue).HasMaxLength(MyMassFutureDbContext.AuditValueMaxLength);
        builder.Property(e => e.NewValue).HasMaxLength(MyMassFutureDbContext.AuditValueMaxLength);
        builder.Property(e => e.Reason).HasMaxLength(500);
        builder.Property(e => e.CorrelationId).HasMaxLength(50);

        // A record's history, everything one user did, and the audit search by date.
        builder.HasIndex(e => new { e.EntityName, e.EntityId, e.OccurredAt });
        builder.HasIndex(e => new { e.ActorUserId, e.OccurredAt });
        builder.HasIndex(e => e.OccurredAt);
        // Everything staff did while impersonating a student.
        builder.HasIndex(e => new { e.ImpersonatedUserId, e.OccurredAt }).HasFilter("[ImpersonatedUserId] IS NOT NULL");
    }
}

internal sealed class SavedReportConfiguration : IEntityTypeConfiguration<SavedReport>
{
    public void Configure(EntityTypeBuilder<SavedReport> builder)
    {
        builder.Property(e => e.Name).HasMaxLength(150);
        builder.Property(e => e.Dataset).HasMaxLength(40);
        builder.Property(e => e.DefinitionJson).IsJson();
        builder.Property(e => e.SharedWithRoles).HasMaxLength(200);
        builder.HasOne(e => e.Owner).WithMany().HasForeignKey(e => e.OwnerId);
    }
}
