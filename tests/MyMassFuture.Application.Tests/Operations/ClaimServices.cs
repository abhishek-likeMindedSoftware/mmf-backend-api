using Microsoft.Extensions.Options;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services;
using MyMassFuture.Application.Services.ClaimForms;
using MyMassFuture.Application.Services.Claims;
using MyMassFuture.Application.Services.Public;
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

    public static ClaimService Claims(TestDbContext context, FakeCurrentUser user, IClock clock, IAuditContext audit) =>
        new(new ClaimRepository(context), new UnitOfWork(context),
            new ClaimFormService(new ProfileRepository(context), new UnitOfWork(context), user, audit, clock),
            CollegeForm(context, user, clock),
            new PublicService(new PublicRepository(context)), new EmailComposer(new ContentRepository(context)),
            Options.Create(new AppLinkSettings { PortalUrl = PortalUrl, ConsoleUrl = "https://console.example.test" }), user, clock);
}
