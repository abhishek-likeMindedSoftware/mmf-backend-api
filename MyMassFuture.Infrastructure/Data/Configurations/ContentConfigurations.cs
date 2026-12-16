using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyMassFuture.Core.Entities;

namespace MyMassFuture.Infrastructure.Data.Configurations;

// 02-data-model.md section 9: content and rules. Each type keeps one Draft and one Published row per key.

internal sealed class ContentBlockConfiguration : IEntityTypeConfiguration<ContentBlock>
{
    public void Configure(EntityTypeBuilder<ContentBlock> builder)
    {
        builder.Property(e => e.Key).HasMaxLength(60);
        builder.Property(e => e.Page).HasMaxLength(40);
        builder.Property(e => e.Language).HasMaxLength(5);
        builder.Property(e => e.Title).HasMaxLength(150);
        builder.ConfigureVersioned("ContentBlocks", nameof(ContentBlock.Key), nameof(ContentBlock.Language));
    }
}

internal sealed class AcknowledgmentTemplateConfiguration : IEntityTypeConfiguration<AcknowledgmentTemplate>
{
    public void Configure(EntityTypeBuilder<AcknowledgmentTemplate> builder)
    {
        builder.Property(e => e.Code).HasMaxLength(40);
        builder.ConfigureVersioned("AcknowledgmentTemplates", nameof(AcknowledgmentTemplate.Code));
    }
}

internal sealed class ConsentTemplateConfiguration : IEntityTypeConfiguration<ConsentTemplate>
{
    public void Configure(EntityTypeBuilder<ConsentTemplate> builder)
    {
        builder.Property(e => e.Code).HasMaxLength(40);
        builder.ConfigureVersioned("ConsentTemplates", nameof(ConsentTemplate.Code));
    }
}

internal sealed class EmailTemplateConfiguration : IEntityTypeConfiguration<EmailTemplate>
{
    public void Configure(EntityTypeBuilder<EmailTemplate> builder)
    {
        builder.Property(e => e.Code).HasMaxLength(40);
        builder.Property(e => e.Language).HasMaxLength(5);
        builder.Property(e => e.Subject).HasMaxLength(200);
        builder.ConfigureVersioned("EmailTemplates", nameof(EmailTemplate.Code), nameof(EmailTemplate.Language));
    }
}

internal sealed class DocumentTemplateConfiguration : IEntityTypeConfiguration<DocumentTemplate>
{
    public void Configure(EntityTypeBuilder<DocumentTemplate> builder)
    {
        builder.Property(e => e.Code).HasMaxLength(40);
        builder.Property(e => e.Language).HasMaxLength(5);
        builder.Property(e => e.Title).HasMaxLength(150);
        builder.Property(e => e.FileName).HasMaxLength(200);
        builder.Property(e => e.StorageKey).HasMaxLength(300);
        builder.Property(e => e.PlaceholdersJson).IsJson().HasDefaultValue("[]");
        builder.ConfigureVersioned("DocumentTemplates", nameof(DocumentTemplate.Code), nameof(DocumentTemplate.Language));
    }
}
