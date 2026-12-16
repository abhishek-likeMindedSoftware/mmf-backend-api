using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyMassFuture.Core.Entities;

namespace MyMassFuture.Infrastructure.Data.Configurations;

// 02-data-model.md section 1: reference and program setup.

internal sealed class InstitutionConfiguration : IEntityTypeConfiguration<Institution>
{
    public void Configure(EntityTypeBuilder<Institution> builder)
    {
        builder.Property(e => e.Code).HasMaxLength(20);
        builder.Property(e => e.Name).HasMaxLength(150);
        builder.Property(e => e.ShortName).HasMaxLength(60);
        builder.Property(e => e.ImageUrl).HasMaxLength(300);
        builder.Property(e => e.Slug).HasMaxLength(80);
        builder.Property(e => e.AddressLine1).HasMaxLength(120);
        builder.Property(e => e.AddressLine2).HasMaxLength(120);
        builder.Property(e => e.City).HasMaxLength(80);
        builder.Property(e => e.State).HasMaxLength(2);
        builder.Property(e => e.PostalCode).HasMaxLength(10);
        builder.Property(e => e.Latitude).HasPrecision(9, 6);
        builder.Property(e => e.Longitude).HasPrecision(9, 6);
        builder.Property(e => e.WebsiteUrl).HasMaxLength(250);
        builder.Property(e => e.AdmissionsEmail).HasMaxLength(150);
        builder.Property(e => e.AdmissionsPhone).HasMaxLength(20);
        builder.HasIndex(e => e.Code).IsUnique();
        builder.HasIndex(e => e.Slug).IsUnique();
    }
}

internal sealed class ProgramConfiguration : IEntityTypeConfiguration<Program>
{
    public void Configure(EntityTypeBuilder<Program> builder)
    {
        builder.Property(e => e.Code).HasMaxLength(30);
        builder.Property(e => e.Name).HasMaxLength(150);
        builder.HasOne(e => e.Institution).WithMany(i => i.Programs).HasForeignKey(e => e.InstitutionId);
        builder.HasOne(e => e.InterestArea).WithMany().HasForeignKey(e => e.InterestAreaId);
        builder.HasIndex(e => new { e.InstitutionId, e.Code }).IsUnique();
    }
}

internal sealed class InterestAreaConfiguration : IEntityTypeConfiguration<InterestArea>
{
    public void Configure(EntityTypeBuilder<InterestArea> builder)
    {
        builder.Property(e => e.Code).HasMaxLength(30);
        builder.Property(e => e.Name).HasMaxLength(80);
        builder.HasIndex(e => e.Code).IsUnique();
    }
}

internal sealed class TermConfiguration : IEntityTypeConfiguration<Term>
{
    public void Configure(EntityTypeBuilder<Term> builder)
    {
        builder.Property(e => e.Code).HasMaxLength(10);
        builder.Property(e => e.Name).HasMaxLength(40);
        builder.HasIndex(e => e.Code).IsUnique();

        // Only one current term.
        builder.HasIndex(e => e.IsCurrent).IsUnique().HasFilter("[IsCurrent] = 1").HasDatabaseName("UX_Terms_Current");
    }
}

internal sealed class HighSchoolConfiguration : IEntityTypeConfiguration<HighSchool>
{
    public void Configure(EntityTypeBuilder<HighSchool> builder)
    {
        builder.Property(e => e.DeseOrgCode).HasMaxLength(10);
        builder.Property(e => e.Name).HasMaxLength(150);
        builder.Property(e => e.District).HasMaxLength(150);
        builder.Property(e => e.City).HasMaxLength(80);
        builder.HasIndex(e => e.DeseOrgCode).IsUnique();
    }
}

internal sealed class ProgramSettingConfiguration : IEntityTypeConfiguration<ProgramSetting>
{
    public void Configure(EntityTypeBuilder<ProgramSetting> builder)
    {
        builder.Property(e => e.ReminderDaysBeforeDeadline).HasMaxLength(30);
        builder.Property(e => e.AllowedUploadTypes).HasMaxLength(100);
        builder.Property(e => e.SupportPhone).HasMaxLength(20);
        builder.Property(e => e.SupportEmail).HasMaxLength(150);
        builder.Property(e => e.AssumptionFields).HasMaxLength(500);
    }
}

internal sealed class LookupCategoryConfiguration : IEntityTypeConfiguration<LookupCategory>
{
    public void Configure(EntityTypeBuilder<LookupCategory> builder)
    {
        builder.Property(e => e.Code).HasMaxLength(40);
        builder.Property(e => e.Name).HasMaxLength(100);
        builder.Property(e => e.Description).HasMaxLength(300);
        builder.HasIndex(e => e.Code).IsUnique();
    }
}

internal sealed class LookupValueConfiguration : IEntityTypeConfiguration<LookupValue>
{
    public void Configure(EntityTypeBuilder<LookupValue> builder)
    {
        builder.Property(e => e.Code).HasMaxLength(40);
        builder.Property(e => e.Label).HasMaxLength(100);
        builder.Property(e => e.TranslationsJson).IsJson();
        builder.HasOne(e => e.LookupCategory).WithMany(c => c.Values).HasForeignKey(e => e.LookupCategoryId);
        builder.HasIndex(e => new { e.LookupCategoryId, e.Code }).IsUnique();
    }
}
