using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyMassFuture.Core.Entities;

namespace MyMassFuture.Infrastructure.Data.Configurations;

// 02-data-model.md section 11: accounts and access.

internal sealed class AppUserConfiguration : IEntityTypeConfiguration<AppUser>
{
    public void Configure(EntityTypeBuilder<AppUser> builder)
    {
        builder.Property(e => e.UserName).HasMaxLength(50);
        builder.Property(e => e.Email).HasMaxLength(150);
        builder.Property(e => e.FirstName).HasMaxLength(60);
        builder.Property(e => e.LastName).HasMaxLength(60);
        builder.Property(e => e.PhoneNumber).HasMaxLength(20);
        builder.Property(e => e.PasswordHash).HasMaxLength(500);
        builder.Property(e => e.DisplayName).HasMaxLength(100);
        builder.Property(e => e.ExternalProvider).HasMaxLength(40);
        builder.Property(e => e.ExternalSubject).HasMaxLength(100);

        builder.HasOne(e => e.Institution).WithMany().HasForeignKey(e => e.InstitutionId);

        builder.HasIndex(e => e.UserName).IsUnique();
        builder.HasIndex(e => e.Email).IsUnique();
        builder.HasIndex(e => new { e.ExternalProvider, e.ExternalSubject }).IsUnique()
            .HasFilter("[ExternalProvider] IS NOT NULL AND [ExternalSubject] IS NOT NULL");
    }
}

internal sealed class AppRoleConfiguration : IEntityTypeConfiguration<AppRole>
{
    public void Configure(EntityTypeBuilder<AppRole> builder)
    {
        builder.Property(e => e.Name).HasMaxLength(50);
        builder.HasIndex(e => e.Name).IsUnique();
    }
}

internal sealed class AppUserRoleConfiguration : IEntityTypeConfiguration<AppUserRole>
{
    public void Configure(EntityTypeBuilder<AppUserRole> builder)
    {
        builder.HasOne(e => e.User).WithMany(u => u.UserRoles).HasForeignKey(e => e.UserId);
        builder.HasOne(e => e.Role).WithMany().HasForeignKey(e => e.RoleId);
        builder.HasIndex(e => new { e.UserId, e.RoleId }).IsUnique();
    }
}

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.Property(e => e.TokenHash).HasMaxLength(100);
        builder.Property(e => e.App).HasMaxLength(10);
        builder.Property(e => e.ReplacedByTokenHash).HasMaxLength(100);
        builder.Property(e => e.CreatedByIpHash).HasMaxLength(100);
        builder.HasOne(e => e.User).WithMany().HasForeignKey(e => e.UserId);
        builder.HasOne(e => e.ImpersonatorUser).WithMany().HasForeignKey(e => e.ImpersonatorUserId);
        builder.HasIndex(e => e.TokenHash).IsUnique();
        builder.HasIndex(e => e.SessionId);
        // Signing out of the console ends the impersonation sessions the staff user started.
        builder.HasIndex(e => e.ImpersonatorUserId).HasFilter("[ImpersonatorUserId] IS NOT NULL");
    }
}

internal sealed class AuthTokenConfiguration : IEntityTypeConfiguration<AuthToken>
{
    public void Configure(EntityTypeBuilder<AuthToken> builder)
    {
        builder.Property(e => e.TokenHash).HasMaxLength(100);
        builder.HasOne(e => e.User).WithMany().HasForeignKey(e => e.UserId);
        builder.HasOne(e => e.ActorUser).WithMany().HasForeignKey(e => e.ActorUserId);
        builder.HasIndex(e => e.TokenHash).IsUnique();
    }
}
