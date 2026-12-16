using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyMassFuture.Core.Entities;

namespace MyMassFuture.Infrastructure.Data.Configurations;

// 02-data-model.md section 7: tasks and documents, and section 8: messages and notifications.

internal sealed class TaskTemplateConfiguration : IEntityTypeConfiguration<TaskTemplate>
{
    public void Configure(EntityTypeBuilder<TaskTemplate> builder)
    {
        builder.Property(e => e.Code).HasMaxLength(40);
        builder.Property(e => e.Title).HasMaxLength(150);
        builder.Property(e => e.Description).HasMaxLength(500);
        builder.Property(e => e.SystemEventCode).HasMaxLength(40);
        builder.HasIndex(e => e.Code).IsUnique();
    }
}

internal sealed class StudentTaskConfiguration : IEntityTypeConfiguration<StudentTask>
{
    public void Configure(EntityTypeBuilder<StudentTask> builder)
    {
        builder.Property(e => e.Title).HasMaxLength(150);
        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);
        builder.HasOne(e => e.TaskTemplate).WithMany().HasForeignKey(e => e.TaskTemplateId);
        builder.HasOne(e => e.Institution).WithMany().HasForeignKey(e => e.InstitutionId);
        builder.HasOne(e => e.DocumentRequest).WithMany().HasForeignKey(e => e.DocumentRequestId);

        // A student has one task per template, and one per document request, however many requests ask at the same moment.
        builder.HasIndex(e => new { e.StudentId, e.TaskTemplateId }).IsUnique().HasFilter("[DocumentRequestId] IS NULL AND [IsDeleted] = 0");
        builder.HasIndex(e => e.DocumentRequestId).IsUnique().HasFilter("[DocumentRequestId] IS NOT NULL AND [IsDeleted] = 0");
    }
}

internal sealed class DocumentRequestConfiguration : IEntityTypeConfiguration<DocumentRequest>
{
    public void Configure(EntityTypeBuilder<DocumentRequest> builder)
    {
        builder.Property(e => e.Title).HasMaxLength(150);
        builder.Property(e => e.Instructions).HasMaxLength(500);
        builder.Property(e => e.ReturnReason).HasMaxLength(300);
        builder.Property(e => e.ReviewedByUserName).HasMaxLength(100);
        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);
        builder.HasOne(e => e.Institution).WithMany().HasForeignKey(e => e.InstitutionId);
    }
}

internal sealed class StudentDocumentConfiguration : IEntityTypeConfiguration<StudentDocument>
{
    public void Configure(EntityTypeBuilder<StudentDocument> builder)
    {
        builder.Property(e => e.FileName).HasMaxLength(200);
        builder.Property(e => e.ContentType).HasMaxLength(60);
        builder.Property(e => e.StorageKey).HasMaxLength(300);
        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);
        builder.HasOne(e => e.DocumentRequest).WithMany().HasForeignKey(e => e.DocumentRequestId);
    }
}

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.Property(e => e.Title).HasMaxLength(150);
        builder.Property(e => e.LinkUrl).HasMaxLength(250);
        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);
        builder.HasOne(e => e.Guardian).WithMany().HasForeignKey(e => e.GuardianId);
        builder.HasOne(e => e.EmailTemplate).WithMany().HasForeignKey(e => e.EmailTemplateId);
        builder.HasExactlyOneOf("CK_Notifications_OneRecipient", nameof(Notification.StudentId), nameof(Notification.GuardianId));

        // The bell and the reminder sender.
        builder.HasIndex(e => new { e.StudentId, e.Status });
        builder.HasIndex(e => new { e.Status, e.ScheduledFor });
    }
}

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.Property(e => e.To).HasMaxLength(254);
        builder.Property(e => e.Subject).HasMaxLength(200);
        builder.Property(e => e.TemplateCode).HasMaxLength(60);
        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);

        // The Outbox grid opens newest first.
        builder.HasIndex(e => e.SentAt);
    }
}

internal sealed class NotificationLogConfiguration : IEntityTypeConfiguration<NotificationLog>
{
    public void Configure(EntityTypeBuilder<NotificationLog> builder)
    {
        builder.Property(e => e.To).HasMaxLength(254);
        builder.Property(e => e.RecipientName).HasMaxLength(150);
        builder.Property(e => e.Subject).HasMaxLength(200);
        builder.Property(e => e.LinkUrl).HasMaxLength(500);
        builder.Property(e => e.TemplateCode).HasMaxLength(60);
        builder.Property(e => e.Provider).HasMaxLength(20);
        builder.Property(e => e.ErrorMessage).HasMaxLength(1000);
        builder.Property(e => e.ProviderMessageId).HasMaxLength(150);
        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);

        // Newest first, and "what did this address get".
        builder.HasIndex(e => e.SentAt);
        builder.HasIndex(e => new { e.To, e.SentAt });
    }
}

internal sealed class NotificationPreferenceConfiguration : IEntityTypeConfiguration<NotificationPreference>
{
    public void Configure(EntityTypeBuilder<NotificationPreference> builder)
    {
        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);
        builder.HasIndex(e => new { e.StudentId, e.Type }).IsUnique();
    }
}

internal sealed class MessageThreadConfiguration : IEntityTypeConfiguration<MessageThread>
{
    public void Configure(EntityTypeBuilder<MessageThread> builder)
    {
        builder.Property(e => e.Subject).HasMaxLength(150);
        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);
        builder.HasOne(e => e.Institution).WithMany().HasForeignKey(e => e.InstitutionId);
        builder.HasOne(e => e.Offer).WithMany().HasForeignKey(e => e.OfferId);
    }
}

internal sealed class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> builder)
    {
        builder.Property(e => e.SenderUserName).HasMaxLength(100);
        builder.HasOne(e => e.Thread).WithMany(t => t.Messages).HasForeignKey(e => e.ThreadId);
        builder.HasMany(e => e.Attachments).WithMany().UsingEntity("MessageAttachments");
    }
}
