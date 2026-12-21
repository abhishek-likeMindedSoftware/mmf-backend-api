using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.Enums;
using static MyMassFuture.Infrastructure.Data.Configurations.ConfigurationExtensions;

namespace MyMassFuture.Infrastructure.Data.Configurations;

// 02-data-model.md section 4: offers, section 5: claims, section 6: delivery to institutions.

internal sealed class OfferConfiguration : IEntityTypeConfiguration<Offer>
{
    public void Configure(EntityTypeBuilder<Offer> builder)
    {
        builder.Property(e => e.AdditionalStepNote).HasMaxLength(500);

        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);
        builder.HasOne(e => e.Institution).WithMany().HasForeignKey(e => e.InstitutionId);
        builder.HasOne(e => e.Program).WithMany().HasForeignKey(e => e.ProgramId);
        builder.HasOne(e => e.Term).WithMany().HasForeignKey(e => e.TermId);
        builder.HasOne(e => e.OfferFile).WithMany().HasForeignKey(e => e.OfferFileId);
        builder.HasOne(e => e.OfferFileRecord).WithMany().HasForeignKey(e => e.OfferFileRecordId);

        // One live offer per student, college and term; superseded versions are kept.
        builder.HasIndex(e => new { e.StudentId, e.InstitutionId, e.TermId }).IsUnique()
            .HasFilter($"[Status] <> {Sql(OfferStatus.Superseded)}")
            .HasDatabaseName("UX_Offers_Student_Institution_Term_Live");
    }
}

internal sealed class OfferCostConfiguration : IEntityTypeConfiguration<OfferCost>
{
    public void Configure(EntityTypeBuilder<OfferCost> builder)
    {
        builder.HasOne(e => e.Offer).WithOne(o => o.Cost).HasForeignKey<OfferCost>(e => e.OfferId);
        builder.HasIndex(e => e.OfferId).IsUnique();
    }
}

internal sealed class AidItemConfiguration : IEntityTypeConfiguration<AidItem>
{
    public void Configure(EntityTypeBuilder<AidItem> builder)
    {
        builder.Property(e => e.Name).HasMaxLength(100);
        builder.HasOne(e => e.Offer).WithMany(o => o.AidItems).HasForeignKey(e => e.OfferId);
    }
}

internal sealed class OfferStudentActionConfiguration : IEntityTypeConfiguration<OfferStudentAction>
{
    public void Configure(EntityTypeBuilder<OfferStudentAction> builder)
    {
        builder.Property(e => e.PrivateNote).HasMaxLength(1000);
        builder.HasOne(e => e.Offer).WithMany().HasForeignKey(e => e.OfferId);
        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);
        builder.HasIndex(e => new { e.OfferId, e.StudentId }).IsUnique();
    }
}

internal sealed class AffordabilityPlanConfiguration : IEntityTypeConfiguration<AffordabilityPlan>
{
    public void Configure(EntityTypeBuilder<AffordabilityPlan> builder)
    {
        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);
        builder.HasOne(e => e.Offer).WithMany().HasForeignKey(e => e.OfferId);
        builder.HasIndex(e => new { e.StudentId, e.OfferId }).IsUnique();
    }
}

internal sealed class ClaimConfiguration : IEntityTypeConfiguration<Claim>
{
    public void Configure(EntityTypeBuilder<Claim> builder)
    {
        builder.Property(e => e.ClaimNumber).HasMaxLength(20);
        builder.Property(e => e.CommunicationLanguage).HasMaxLength(5);
        builder.Property(e => e.WithdrawReasonCode).HasMaxLength(40);
        builder.Property(e => e.WithdrawnBy).HasMaxLength(100);
        builder.Property(e => e.TypedName).HasMaxLength(200);
        builder.Property(e => e.ContactEmail).HasMaxLength(254);
        builder.Property(e => e.ContactMobilePhone).HasMaxLength(20);
        builder.HasOne<ProfileTemplate>().WithMany().HasForeignKey(e => e.ClaimFormTemplateId).OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);
        builder.HasOne(e => e.Offer).WithMany().HasForeignKey(e => e.OfferId);
        builder.HasOne(e => e.Institution).WithMany().HasForeignKey(e => e.InstitutionId);
        builder.HasOne(e => e.Program).WithMany().HasForeignKey(e => e.ProgramId);
        builder.HasOne(e => e.Term).WithMany().HasForeignKey(e => e.TermId);

        builder.HasIndex(e => e.ClaimNumber).IsUnique();

        // How many claims a student holds is Program Settings "Active claims per student", checked by the claim service. The
        // database keeps what is true whatever that limit: one claim in progress per student, and one open claim per college.
        builder.HasIndex(e => e.StudentId).IsUnique()
            .HasFilter($"[Status] = {Sql(ClaimStatus.Draft)}")
            .HasDatabaseName("UX_Claims_Student_Draft");
        builder.HasIndex(e => new { e.StudentId, e.InstitutionId }).IsUnique()
            .HasFilter($"[Status] IN ({Sql(ClaimStatus.Draft)}, {Sql(ClaimStatus.Submitted)}, {Sql(ClaimStatus.Delivered)}, {Sql(ClaimStatus.Acknowledged)})")
            .HasDatabaseName("UX_Claims_Student_Institution_Open");

        // Institution users list their college's claims by status.
        builder.HasIndex(e => new { e.InstitutionId, e.Status });
    }
}

internal sealed class ClaimAcknowledgmentConfiguration : IEntityTypeConfiguration<ClaimAcknowledgment>
{
    public void Configure(EntityTypeBuilder<ClaimAcknowledgment> builder)
    {
        builder.HasOne(e => e.Claim).WithMany(c => c.Acknowledgments).HasForeignKey(e => e.ClaimId);
        builder.HasOne(e => e.AcknowledgmentTemplate).WithMany().HasForeignKey(e => e.AcknowledgmentTemplateId);
    }
}

internal sealed class ClaimProgramConfiguration : IEntityTypeConfiguration<ClaimProgram>
{
    public void Configure(EntityTypeBuilder<ClaimProgram> builder)
    {
        builder.HasOne(e => e.Claim).WithMany(c => c.ProgramChoices).HasForeignKey(e => e.ClaimId);
        builder.HasOne(e => e.Program).WithMany().HasForeignKey(e => e.ProgramId);

        // A program is chosen once per claim.
        builder.HasIndex(e => new { e.ClaimId, e.ProgramId }).IsUnique();
    }
}

internal sealed class ClaimConsentConfiguration : IEntityTypeConfiguration<ClaimConsent>
{
    public void Configure(EntityTypeBuilder<ClaimConsent> builder)
    {
        builder.HasOne(e => e.Claim).WithMany(c => c.Consents).HasForeignKey(e => e.ClaimId);
        builder.HasOne(e => e.ConsentTemplate).WithMany().HasForeignKey(e => e.ConsentTemplateId);
        builder.HasOne(e => e.Guardian).WithMany().HasForeignKey(e => e.GuardianId);
    }
}

internal sealed class ClaimEventConfiguration : IEntityTypeConfiguration<ClaimEvent>
{
    public void Configure(EntityTypeBuilder<ClaimEvent> builder)
    {
        builder.Property(e => e.Summary).HasMaxLength(200);
        builder.HasOne(e => e.Student).WithMany().HasForeignKey(e => e.StudentId);
        builder.HasOne(e => e.Claim).WithMany(c => c.Events).HasForeignKey(e => e.ClaimId);
        builder.HasOne(e => e.Offer).WithMany().HasForeignKey(e => e.OfferId);

        // Activity: a student's events, newest first.
        builder.HasIndex(e => new { e.StudentId, e.OccurredAt });
    }
}

internal sealed class InstitutionChannelConfiguration : IEntityTypeConfiguration<InstitutionChannel>
{
    public void Configure(EntityTypeBuilder<InstitutionChannel> builder)
    {
        builder.Property(e => e.EndpointUrl).HasMaxLength(250);
        builder.Property(e => e.SecretName).HasMaxLength(100);
        builder.Property(e => e.PayloadVersion).HasMaxLength(10);
        builder.HasOne(e => e.Institution).WithMany(i => i.Channels).HasForeignKey(e => e.InstitutionId);

        // One active channel per institution.
        builder.HasIndex(e => e.InstitutionId).IsUnique().HasFilter("[IsActive] = 1")
            .HasDatabaseName("UX_InstitutionChannels_Institution_Active");
    }
}

internal sealed class DeliveryConfiguration : IEntityTypeConfiguration<Delivery>
{
    public void Configure(EntityTypeBuilder<Delivery> builder)
    {
        builder.Property(e => e.LastError).HasMaxLength(1000);
        builder.Property(e => e.PayloadVersion).HasMaxLength(10);
        builder.Property(e => e.PayloadJson).IsJson();
        builder.Property(e => e.AcknowledgedByUserName).HasMaxLength(100);

        builder.HasOne(e => e.Claim).WithMany(c => c.Deliveries).HasForeignKey(e => e.ClaimId);
        builder.HasOne(e => e.Institution).WithMany().HasForeignKey(e => e.InstitutionId);
        builder.HasOne(e => e.Channel).WithMany().HasForeignKey(e => e.ChannelId);

        // The delivery worker picks Queued, and Failed rows whose next attempt is due.
        builder.HasIndex(e => new { e.Status, e.NextAttemptAt });
        builder.HasIndex(e => new { e.InstitutionId, e.Status });
    }
}

internal sealed class DeliveryAttemptConfiguration : IEntityTypeConfiguration<DeliveryAttempt>
{
    public void Configure(EntityTypeBuilder<DeliveryAttempt> builder)
    {
        builder.Property(e => e.Error).HasMaxLength(1000);
        builder.Property(e => e.TriggeredBy).HasMaxLength(100);
        builder.Property(e => e.ResendReason).HasMaxLength(500);
        builder.HasOne(e => e.Delivery).WithMany(d => d.Attempts).HasForeignKey(e => e.DeliveryId);
        builder.HasIndex(e => new { e.DeliveryId, e.AttemptNumber }).IsUnique();
    }
}

internal sealed class ConsentRequestConfiguration : IEntityTypeConfiguration<ConsentRequest>
{
    public void Configure(EntityTypeBuilder<ConsentRequest> builder)
    {
        builder.Property(e => e.TokenHash).HasMaxLength(100);
        builder.Property(e => e.TypedName).HasMaxLength(120);
        builder.Property(e => e.IpAddress).HasMaxLength(64);
        builder.Property(e => e.UserAgent).HasMaxLength(300);

        builder.HasOne(e => e.Claim).WithMany().HasForeignKey(e => e.ClaimId);
        builder.HasOne(e => e.GuardianAccess).WithMany().HasForeignKey(e => e.GuardianAccessId);
        builder.HasOne(e => e.ConsentTemplate).WithMany().HasForeignKey(e => e.ConsentTemplateId);

        builder.HasIndex(e => e.TokenHash).IsUnique();

        // One open request per claim and guardian.
        builder.HasIndex(e => new { e.ClaimId, e.GuardianAccessId })
            .IsUnique()
            .HasFilter($"[IsDeleted] = 0 AND [Status] = {Sql(ConsentRequestStatus.Requested)}");
    }
}
