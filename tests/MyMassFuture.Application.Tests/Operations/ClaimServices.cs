using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services;
using MyMassFuture.Application.Services.ClaimForms;
using MyMassFuture.Application.Services.Claims;
using MyMassFuture.Application.Services.Deliveries;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Application.Services.Public;
using MyMassFuture.Application.Services.WorkItems;
using MyMassFuture.Application.Tests.Auth;
using MyMassFuture.Application.Tests.Data;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.DTOs;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>Builds the claim services the way the app wires them, on a test database context.</summary>
internal static class ClaimServices
{
    public const string PortalUrl = "https://portal.example.test";

    public static ClaimCollegeFormService CollegeForm(TestDbContext context, FakeCurrentUser user, IClock clock) =>
        new(new ClaimRepository(context), new ProfileRepository(context), new ReferenceRepository(context), new UnitOfWork(context), user, clock);

    public static StudentEmails Emails(TestDbContext context, INotificationSender? sender = null) =>
        new(new ClaimRepository(context), new RecordsRepository(context), new EmailComposer(new ContentRepository(context)),
            sender ?? new RecordingEmailSender(), Options.Create(new AppLinkSettings { PortalUrl = PortalUrl, ConsoleUrl = "https://console.example.test" }),
            NullLogger<StudentEmails>.Instance);

    /// <summary>The claim service; deliveries go to <paramref name="sender"/>, or to a college that accepts everything.</summary>
    public static ClaimService Claims(TestDbContext context, FakeCurrentUser user, IClock clock, IAuditContext audit, IInstitutionDeliverySender? sender = null) =>
        new(new ClaimRepository(context), new UnitOfWork(context),
            new ClaimFormService(new ProfileRepository(context), new UnitOfWork(context), user, audit, clock),
            CollegeForm(context, user, clock),
            new PublicService(new PublicRepository(context)), new EmailComposer(new ContentRepository(context)),
            Options.Create(new AppLinkSettings { PortalUrl = PortalUrl, ConsoleUrl = "https://console.example.test" }), user, clock,
            Dispatcher(context, user, clock, audit, sender ?? new FakeDeliverySender()), Emails(context));

    /// <summary>The console Claims service; withdrawal records go to <paramref name="sender"/>, or to a college that accepts everything.</summary>
    public static ConsoleClaimService ConsoleClaims(
        TestDbContext context, FakeCurrentUser user, IClock clock, IAuditContext audit, IInstitutionDeliverySender? sender = null) =>
        new(new ClaimRepository(context), new ProfileRepository(context), new ReferenceRepository(context),
            new GridService(new EfGridQueryExecutor(), audit, new UnitOfWork(context), clock), new UnitOfWork(context), user, audit,
            Dispatcher(context, user, clock, audit, sender ?? new FakeDeliverySender()), clock);

    public static DeliveryDispatcher Dispatcher(TestDbContext context, FakeCurrentUser user, IClock clock, IAuditContext audit, IInstitutionDeliverySender sender) =>
        new(new DeliveryRepository(context), new ClaimRepository(context), new ProfileRepository(context), new ReferenceRepository(context),
            new WorkItemRepository(context), new WorkItemFactory(new WorkItemRepository(context), clock), sender,
            new UnitOfWork(context), user, audit, clock, NullLogger<DeliveryDispatcher>.Instance);
}
