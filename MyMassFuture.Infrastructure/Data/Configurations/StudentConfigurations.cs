using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyMassFuture.Core.Entities;

namespace MyMassFuture.Infrastructure.Data.Configurations;

// 02-data-model.md section 2: student profile, and section 3: identity and linking.

internal sealed class StudentConfiguration : IEntityTypeConfiguration<Student>
{
    public void Configure(EntityTypeBuilder<Student> builder)
    {
        builder.Property(e => e.Sasid).HasMaxLength(10);
        builder.Property(e => e.FirstName).HasMaxLength(60);
        builder.Property(e => e.MiddleName).HasMaxLength(60);
        builder.Property(e => e.LastName).HasMaxLength(60);
        builder.Property(e => e.Suffix).HasMaxLength(10);
        builder.Property(e => e.PreferredName).HasMaxLength(60);
        builder.Property(e => e.MiddleSchoolName).HasMaxLength(150);
        builder.Property(e => e.AddressLine1).HasMaxLength(120);
        builder.Property(e => e.AddressLine2).HasMaxLength(120);
        builder.Property(e => e.City).HasMaxLength(80);
        builder.Property(e => e.State).HasMaxLength(2);
        builder.Property(e => e.PostalCode).HasMaxLength(10);
        builder.Property(e => e.Email).HasMaxLength(150);
        builder.Property(e => e.MobilePhone).HasMaxLength(20);
        builder.Property(e => e.PreferredLanguage).HasMaxLength(5);
        builder.Property(e => e.DeseRecordId).HasMaxLength(40);

        builder.HasOne(e => e.HighSchool).WithMany().HasForeignKey(e => e.HighSchoolId);
        builder.HasOne(e => e.User).WithOne().HasForeignKey<Student>(e => e.UserId);

        builder.HasIndex(e => e.Sasid).IsUnique();
        builder.HasIndex(e => e.UserId).IsUnique().HasFilter("[UserId] IS NOT NULL");
        builder.HasIndex(e => e.DeseRecordId).IsUnique().HasFilter("[DeseRecordId] IS NOT NULL");

        // Find your record: last name, first name and date of birth.
        builder.HasIndex(e => new { e.LastName, e.FirstName, e.DateOfBirth });
    }
}

internal sealed class StudentInvitationConfiguration : IEntityTypeConfiguration<StudentInvitation>
{
    public void Configure(EntityTypeBuilder<StudentInvitation> builder)
    {
        builder.Property(e => e.Email).HasMaxLength(150);
        builder.Property(e => e.TokenHash).HasMaxLength(100);
        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);
        builder.HasIndex(e => e.TokenHash).IsUnique().HasFilter("[IsDeleted] = 0");
    }
}

internal sealed class FieldPolicyConfiguration : IEntityTypeConfiguration<FieldPolicy>
{
    public void Configure(EntityTypeBuilder<FieldPolicy> builder)
    {
        builder.Property(e => e.EntityName).HasMaxLength(60);
        builder.Property(e => e.FieldName).HasMaxLength(60);
        builder.Property(e => e.Section).HasMaxLength(40);
        builder.Property(e => e.DisplayLabel).HasMaxLength(80);
        builder.Property(e => e.SourceLabel).HasMaxLength(60);
        builder.Property(e => e.HelpText).HasMaxLength(300);
        builder.HasIndex(e => new { e.EntityName, e.FieldName }).IsUnique();
    }
}

internal sealed class ProfileChangeRequestConfiguration : IEntityTypeConfiguration<ProfileChangeRequest>
{
    public void Configure(EntityTypeBuilder<ProfileChangeRequest> builder)
    {
        builder.Property(e => e.FieldName).HasMaxLength(60);
        builder.Property(e => e.CurrentValue).HasMaxLength(300);
        builder.Property(e => e.RequestedValue).HasMaxLength(300);
        builder.Property(e => e.Reason).HasMaxLength(500);
        builder.Property(e => e.ReviewedByUserName).HasMaxLength(100);
        builder.Property(e => e.ResolutionNote).HasMaxLength(500);

        // The Profile corrections grid opens on the open requests, oldest first.
        builder.HasIndex(e => new { e.Status, e.CreatedAt });

        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);
        builder.HasOne(e => e.SupportingDocument).WithMany().HasForeignKey(e => e.SupportingDocumentId);
        builder.HasOne(e => e.WorkQueueItem).WithMany().HasForeignKey(e => e.WorkQueueItemId);

        // One open request per field is a service rule; this index serves it.
        builder.HasIndex(e => new { e.StudentId, e.FieldName, e.Status });
    }
}

internal sealed class StudentPreferenceConfiguration : IEntityTypeConfiguration<StudentPreference>
{
    public void Configure(EntityTypeBuilder<StudentPreference> builder)
    {
        builder.Property(e => e.Priority1Code).HasMaxLength(40);
        builder.Property(e => e.Priority2Code).HasMaxLength(40);
        builder.Property(e => e.Priority3Code).HasMaxLength(40);
        builder.Property(e => e.RegionsCsv).HasMaxLength(120);

        builder.HasOne(e => e.Student).WithOne(s => s.Preference).HasForeignKey<StudentPreference>(e => e.StudentId);
        builder.HasIndex(e => e.StudentId).IsUnique();

        builder.HasMany(e => e.InterestAreas).WithMany().UsingEntity("StudentInterestAreas");
    }
}

internal sealed class GuardianConfiguration : IEntityTypeConfiguration<Guardian>
{
    public void Configure(EntityTypeBuilder<Guardian> builder)
    {
        builder.Property(e => e.FirstName).HasMaxLength(60);
        builder.Property(e => e.LastName).HasMaxLength(60);
        builder.Property(e => e.Email).HasMaxLength(150);
        builder.Property(e => e.MobilePhone).HasMaxLength(20);
        builder.HasOne(e => e.User).WithOne().HasForeignKey<Guardian>(e => e.UserId);
        builder.HasIndex(e => e.UserId).IsUnique().HasFilter("[UserId] IS NOT NULL");
    }
}

internal sealed class GuardianAccessConfiguration : IEntityTypeConfiguration<GuardianAccess>
{
    public void Configure(EntityTypeBuilder<GuardianAccess> builder)
    {
        builder.Property(e => e.InviteEmail).HasMaxLength(150);
        builder.Property(e => e.RelationshipCode).HasMaxLength(40);
        builder.Property(e => e.InviteTokenHash).HasMaxLength(100);

        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);
        builder.HasOne(e => e.Guardian).WithMany().HasForeignKey(e => e.GuardianId);

        // Invite links are looked up by the hash of their token.
        builder.HasIndex(e => e.InviteTokenHash).IsUnique();
    }
}

internal sealed class LinkAttemptConfiguration : IEntityTypeConfiguration<LinkAttempt>
{
    public void Configure(EntityTypeBuilder<LinkAttempt> builder)
    {
        builder.Property(e => e.EnteredFirstName).HasMaxLength(60);
        builder.Property(e => e.EnteredLastName).HasMaxLength(60);
        builder.Property(e => e.EnteredEmail).HasMaxLength(150);
        builder.Property(e => e.QuestionCodesAsked).HasMaxLength(200);
        builder.Property(e => e.ClientIpHash).HasMaxLength(100);

        builder.HasOne(e => e.User).WithMany().HasForeignKey(e => e.UserId);
        builder.HasOne(e => e.CandidateStudent).WithMany().HasForeignKey(e => e.CandidateStudentId);
    }
}

internal sealed class IdentityQuestionConfiguration : IEntityTypeConfiguration<IdentityQuestion>
{
    public void Configure(EntityTypeBuilder<IdentityQuestion> builder)
    {
        builder.Property(e => e.Code).HasMaxLength(40);
        builder.Property(e => e.Prompt).HasMaxLength(200);
        builder.Property(e => e.SourceField).HasMaxLength(60);
        builder.Property(e => e.DistractorRule).HasMaxLength(60);
        builder.HasIndex(e => e.Code).IsUnique();
    }
}
