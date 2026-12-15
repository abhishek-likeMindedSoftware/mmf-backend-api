using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.Enums;
using static MyMassFuture.Infrastructure.Data.Configurations.ConfigurationExtensions;

namespace MyMassFuture.Infrastructure.Data.Configurations;

// 02-data-model.md section 12: profile templates (dynamic questions), adapted from axcces-manager ProfileConfig/ProfileData.

internal sealed class ProfileQuestionConfiguration : IEntityTypeConfiguration<ProfileQuestion>
{
    public void Configure(EntityTypeBuilder<ProfileQuestion> builder)
    {
        builder.Property(e => e.QuestionKey).HasMaxLength(60);
        builder.Property(e => e.Label).HasMaxLength(200);
        builder.Property(e => e.HelpText).HasMaxLength(500);
        builder.Property(e => e.Placeholder).HasMaxLength(100);
        builder.Property(e => e.ChoiceCategory).HasMaxLength(40);
        builder.Property(e => e.ConfigJson).IsJson();
        builder.Property(e => e.TranslationsJson).IsJson();

        builder.HasOne(e => e.BoundFieldPolicy).WithOne().HasForeignKey<ProfileQuestion>(e => e.BoundFieldPolicyId);
        builder.HasOne<Institution>().WithMany().HasForeignKey(e => e.OwnerInstitutionId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.QuestionKey).IsUnique();
        builder.HasIndex(e => e.BoundFieldPolicyId).IsUnique().HasFilter("[BoundFieldPolicyId] IS NOT NULL");
    }
}

internal sealed class ProfileSectionConfiguration : IEntityTypeConfiguration<ProfileSection>
{
    public void Configure(EntityTypeBuilder<ProfileSection> builder)
    {
        builder.Property(e => e.SectionKey).HasMaxLength(60);
        builder.Property(e => e.Title).HasMaxLength(150);
        builder.Property(e => e.Description).HasMaxLength(500);
        builder.Property(e => e.RulesJson).IsJson();
        builder.Property(e => e.TranslationsJson).IsJson();

        builder.HasOne(e => e.ParentSection).WithMany(s => s.SubSections).HasForeignKey(e => e.ParentSectionId);
        builder.HasOne<Institution>().WithMany().HasForeignKey(e => e.OwnerInstitutionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => e.SectionKey).IsUnique();
    }
}

internal sealed class ProfileSectionQuestionConfiguration : IEntityTypeConfiguration<ProfileSectionQuestion>
{
    public void Configure(EntityTypeBuilder<ProfileSectionQuestion> builder)
    {
        builder.Property(e => e.RulesJson).IsJson();
        builder.HasOne(e => e.Section).WithMany(s => s.Questions).HasForeignKey(e => e.SectionId);
        builder.HasOne(e => e.Question).WithMany().HasForeignKey(e => e.QuestionId);
        builder.HasIndex(e => new { e.SectionId, e.QuestionId }).IsUnique();
    }
}

internal sealed class ProfileTemplateConfiguration : IEntityTypeConfiguration<ProfileTemplate>
{
    public void Configure(EntityTypeBuilder<ProfileTemplate> builder)
    {
        builder.Property(e => e.Code).HasMaxLength(40);
        builder.Property(e => e.Name).HasMaxLength(150);
        builder.Property(e => e.Description).HasMaxLength(500);
        builder.Property(e => e.PublishedByUserName).HasMaxLength(100);

        builder.HasOne(e => e.Term).WithMany().HasForeignKey(e => e.TermId);
        builder.HasOne(e => e.Institution).WithMany().HasForeignKey(e => e.InstitutionId);

        builder.HasIndex([nameof(ProfileTemplate.Code), nameof(ProfileTemplate.Version)], "UX_ProfileTemplates_Version").IsUnique();
        builder.HasIndex([nameof(ProfileTemplate.Code)], "UX_ProfileTemplates_Draft").IsUnique()
            .HasFilter($"[Status] = {Sql(PublishStatus.Draft)}");

        // One Published template per scope. HasFilter replaces EF's default "IS NOT NULL" filter, so on SQL Server a
        // null term or institution (the default template) counts as a value and stays unique too.
        builder.HasIndex(
                [nameof(ProfileTemplate.Purpose), nameof(ProfileTemplate.Audience), nameof(ProfileTemplate.TermId), nameof(ProfileTemplate.InstitutionId)],
                "UX_ProfileTemplates_Published_Scope")
            .IsUnique()
            .HasFilter($"[Status] = {Sql(PublishStatus.Published)}");
    }
}

internal sealed class ProfileTemplateSectionConfiguration : IEntityTypeConfiguration<ProfileTemplateSection>
{
    public void Configure(EntityTypeBuilder<ProfileTemplateSection> builder)
    {
        builder.HasOne(e => e.Template).WithMany(t => t.Sections).HasForeignKey(e => e.TemplateId);
        builder.HasOne(e => e.Section).WithMany().HasForeignKey(e => e.SectionId);
        builder.HasIndex(e => new { e.TemplateId, e.SectionId }).IsUnique();
    }
}

internal sealed class ProfileSubmissionConfiguration : IEntityTypeConfiguration<ProfileSubmission>
{
    public void Configure(EntityTypeBuilder<ProfileSubmission> builder)
    {
        builder.HasOne(e => e.Template).WithMany().HasForeignKey(e => e.TemplateId);
        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);
        builder.HasOne(e => e.Guardian).WithMany().HasForeignKey(e => e.GuardianId);
        builder.HasOne(e => e.Claim).WithMany().HasForeignKey(e => e.ClaimId);
        builder.HasExactlyOneOf("CK_ProfileSubmissions_OneOwner", nameof(ProfileSubmission.StudentId), nameof(ProfileSubmission.GuardianId));

        // HasFilter(null): nulls count as values on SQL Server, so (template, student, no guardian, no claim) is unique.
        builder.HasIndex(e => new { e.TemplateId, e.StudentId, e.GuardianId, e.ClaimId }).IsUnique().HasFilter(null);
    }
}

internal sealed class ProfileSectionEntryConfiguration : IEntityTypeConfiguration<ProfileSectionEntry>
{
    public void Configure(EntityTypeBuilder<ProfileSectionEntry> builder)
    {
        builder.HasOne(e => e.Section).WithMany().HasForeignKey(e => e.SectionId);
        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);
        builder.HasOne(e => e.Guardian).WithMany().HasForeignKey(e => e.GuardianId);
        builder.HasOne(e => e.Claim).WithMany().HasForeignKey(e => e.ClaimId);
        builder.HasExactlyOneOf("CK_ProfileSectionEntries_OneOwner", nameof(ProfileSectionEntry.StudentId), nameof(ProfileSectionEntry.GuardianId));
    }
}

internal sealed class ProfileAnswerConfiguration : IEntityTypeConfiguration<ProfileAnswer>
{
    public void Configure(EntityTypeBuilder<ProfileAnswer> builder)
    {
        builder.Property(e => e.ValueText).HasMaxLength(4000);
        builder.Property(e => e.ValueNumber).HasPrecision(18, 4);
        builder.Property(e => e.ValueJson).IsJson();

        builder.HasOne(e => e.Question).WithMany().HasForeignKey(e => e.QuestionId);
        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);
        builder.HasOne(e => e.Guardian).WithMany().HasForeignKey(e => e.GuardianId);
        builder.HasOne(e => e.Claim).WithMany().HasForeignKey(e => e.ClaimId);
        builder.HasOne(e => e.Document).WithMany().HasForeignKey(e => e.DocumentId);

        // Removing a repeatable entry removes its answers (03-business-rules.md section 2.1).
        builder.HasOne(e => e.SectionEntry).WithMany(s => s.Answers).HasForeignKey(e => e.SectionEntryId).CascadeOnDelete();

        builder.HasExactlyOneOf("CK_ProfileAnswers_OneOwner", nameof(ProfileAnswer.StudentId), nameof(ProfileAnswer.GuardianId));

        // HasFilter(null): nulls count as values on SQL Server, so a person has one answer per question, claim and entry.
        builder.HasIndex(e => new { e.QuestionId, e.StudentId, e.GuardianId, e.ClaimId, e.SectionEntryId }).IsUnique().HasFilter(null);

        // Building a form reads every answer of one person (and one claim) at once.
        builder.HasIndex(e => new { e.StudentId, e.ClaimId });
    }
}
