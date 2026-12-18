using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Services;
using MyMassFuture.Application.Services.Audit;
using MyMassFuture.Application.Services.Reports;
using MyMassFuture.Application.Services.Reports.Builder;
using MyMassFuture.Application.Services.Auth;
using MyMassFuture.Application.Services.DataSources;
using MyMassFuture.Application.Services.Deliveries;
using MyMassFuture.Application.Services.DocumentTemplates;
using MyMassFuture.Application.Services.Demo;
using MyMassFuture.Application.Tests.Auth;
using MyMassFuture.Infrastructure.Seeding;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Application.Services.Linking;
using MyMassFuture.Application.Services.OfferFiles;
using MyMassFuture.Application.Services.Offers;
using MyMassFuture.Application.Services.Reference;
using MyMassFuture.Application.Services.Students;
using MyMassFuture.Application.Services.WorkItems;
using MyMassFuture.Application.Tests.Data;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Application.Tests.Seeding;
using MyMassFuture.Application.Common;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.Enums;
using MyMassFuture.TestSupport;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>
/// The demo seed (offer files v1 and v2, the work queue, Jordan not linked and Lin locked) on SQLite, and the B5 and B6
/// services over a new context per call, as one API request would build them.
/// </summary>
internal sealed class OperationsTestHost : IDisposable
{
    public SqliteTestDb Db { get; } = new();

    public const string PortalUrl = "https://portal.test.example";
    public const string ConsoleUrl = "https://console.test.example";

    public InMemoryFileStorage Storage { get; } = new();

    public void Dispose() => Db.Dispose();

    public async Task SeedAsync(bool demoDeliveries = false)
    {
        await using var db = Db.NewContext();
        await SeedTestHost.Seeder(db, Db.AuditContext, Db.Clock, SeedTestHost.Settings(demoDeliveries: demoDeliveries)).SeedAsync();
    }

    /// <summary>The delivery service over a new context; records go to <paramref name="sender"/>.</summary>
    public async Task<T> Deliveries<T>(FakeCurrentUser user, FakeDeliverySender sender, Func<IDeliveryService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        var service = new DeliveryService(
            new DeliveryRepository(context), new ClaimRepository(context), ClaimServices.Dispatcher(context, user, Db.Clock, Db.AuditContext, sender),
            Grid(context), new EfGridQueryExecutor(), new UnitOfWork(context), user, Db.Clock);
        return await act(service);
    }

    /// <summary>The data source service over a new context, with the delivery runner sending to <paramref name="sender"/>.</summary>
    public async Task<T> DataSources<T>(FakeCurrentUser user, FakeDeliverySender sender, Func<IDataSourceService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        var deliveries = new DeliveryRepository(context);
        var runner = new InstitutionDeliveryRunner(deliveries, ClaimServices.Dispatcher(context, user, Db.Clock, Db.AuditContext, sender), Db.Clock);
        var service = new DataSourceService(
            new DataSourceRepository(context), [runner], new UnitOfWork(context), user, Db.AuditContext, Db.Clock);
        return await act(service);
    }

    /// <summary>The address of the REST channel <see cref="RestDeliveryAsync"/> puts a college on.</summary>
    public const string RestEndpoint = "https://college.example.test/intents";

    /// <summary>
    /// The seed delivers every record through the college portal, which cannot fail. For the send, retry and resend rules
    /// this puts the college on a REST channel (records then go to the test's <see cref="FakeDeliverySender"/>) and takes
    /// one of its delivered claims back to a record the college does not have yet: Queued with no attempts, or Failed after
    /// <paramref name="failedAttempts"/> refused attempts with no retry due. A record that used up its attempts has its High
    /// DeliveryFailure work item, as the dispatcher leaves it. Each call takes another claim.
    /// </summary>
    public async Task<Guid> RestDeliveryAsync(string institutionCode, int failedAttempts = 0)
    {
        await using var db = Db.NewContext();
        var channel = await db.InstitutionChannels.SingleAsync(c => c.Institution.Code == institutionCode && c.IsActive);
        channel.ChannelType = ChannelType.RestApi;
        channel.EndpointUrl = RestEndpoint;

        var delivered = await db.Deliveries
            .Include(d => d.Claim).ThenInclude(c => c.Institution)
            .Where(d => d.ChannelId == channel.Id && d.Action == DeliveryAction.Claim && d.Status == DeliveryStatus.Delivered
                && d.Claim.Status == ClaimStatus.Delivered)
            .OrderByDescending(d => d.Claim.ClaimNumber)
            .FirstAsync();
        var claim = delivered.Claim;
        claim.Status = ClaimStatus.Submitted;
        db.Deliveries.Remove(delivered);

        var now = Db.Clock.UtcNow;
        var failed = failedAttempts > 0;
        var error = failed ? FakeDeliverySender.RefusedError : null;
        var record = new Core.Entities.Delivery
        {
            Id = Guid.NewGuid(),
            ClaimId = claim.Id,
            InstitutionId = claim.InstitutionId,
            ChannelId = channel.Id,
            Action = DeliveryAction.Claim,
            Status = failed ? DeliveryStatus.Failed : DeliveryStatus.Queued,
            PayloadVersion = delivered.PayloadVersion,
            PayloadJson = delivered.PayloadJson,
            AttemptCount = failedAttempts,
            LastAttemptAt = failed ? now : null,
            LastError = error,
        };
        for (var attempt = 1; attempt <= failedAttempts; attempt++)
        {
            record.Attempts.Add(new Core.Entities.DeliveryAttempt
            {
                AttemptNumber = attempt, AttemptedAt = now, Succeeded = false, HttpStatus = FakeDeliverySender.RefusedStatus, Error = error,
                TriggeredBy = DeliveryDispatcher.SystemTrigger,
            });
        }

        db.Deliveries.Add(record);
        var maxAttempts = await db.ProgramSettings.Select(s => s.DeliveryMaxAttempts).SingleAsync();
        if (failed && failedAttempts >= maxAttempts)
        {
            await new WorkItemFactory(new WorkItemRepository(db), Db.Clock).AddAsync(
                WorkItemType.DeliveryFailure, Priority.High,
                WorkItemFactory.DeliveryFailedSummary(claim.ClaimNumber, claim.Institution.ShortName, failedAttempts, error),
                claim.StudentId, WorkItemFactory.DeliveryEntity, record.Id, default);
        }

        await db.SaveChangesAsync();
        return record.Id;
    }

    /// <summary>A college user of the persona's college (Dana: Salem State).</summary>
    public async Task<FakeCurrentUser> InstitutionUserAsync(string persona = "dana")
    {
        var email = DemoPersonas.All.Single(p => p.Key == persona).Email;
        var user = await Query(db => db.AppUsers.SingleAsync(u => u.Email == email));
        return new FakeCurrentUser
        {
            IsAuthenticated = true,
            UserId = user.Id,
            UserName = user.UserName,
            Email = user.Email,
            Roles = [RoleConstants.InstitutionUser],
            App = AppNames.Console,
            InstitutionId = user.InstitutionId,
            ActorType = ActorType.Institution,
            ActorId = $"institution:{user.UserName}",
        };
    }

    /// <summary>A staff persona with its real account id, so assignments and audit rows point at a seeded user.</summary>
    public async Task<FakeCurrentUser> StaffAsync(string persona, string role)
    {
        var email = DemoPersonas.All.Single(p => p.Key == persona).Email;
        var user = await Query(db => db.AppUsers.SingleAsync(u => u.Email == email));
        var fake = FakeCurrentUser.Staff(user.UserName, role);
        fake.UserId = user.Id;
        fake.Email = user.Email;
        return fake;
    }

    public Task<FakeCurrentUser> LuisAsync() => StaffAsync("luis", RoleConstants.OperationsAnalyst);

    public Task<FakeCurrentUser> ErinAsync() => StaffAsync("erin", RoleConstants.ProgramAdministrator);

    public Task<FakeCurrentUser> ReadOnlyAsync() => StaffAsync("luis", RoleConstants.ReadOnly);

    /// <summary>A signed-in student account that has not linked yet (no student_id).</summary>
    public async Task<FakeCurrentUser> StudentAccountAsync(string persona)
    {
        var email = DemoPersonas.All.Single(p => p.Key == persona).Email;
        var user = await Query(db => db.AppUsers.SingleAsync(u => u.Email == email));
        return new FakeCurrentUser
        {
            IsAuthenticated = true,
            UserId = user.Id,
            UserName = user.UserName,
            Email = user.Email,
            Roles = [RoleConstants.Student],
            App = AppNames.Portal,
            ActorType = ActorType.Student,
            ActorId = $"student:{user.Id}",
            IpAddress = "203.0.113.7",
        };
    }

    public async Task<T> OfferFiles<T>(FakeCurrentUser user, Func<IOfferFileService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        var workItems = new WorkItemRepository(context);
        var service = new OfferFileService(
            new OfferFileRepository(context), new DataSourceRepository(context), new ReferenceRepository(context), workItems, new WorkItemFactory(workItems, Db.Clock),
            Storage, new UnitOfWork(context), user, Db.Clock, Grid(context));
        return await act(service);
    }

    public async Task<T> WorkItems<T>(FakeCurrentUser user, Func<IWorkItemService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        var service = new WorkItemService(
            new WorkItemRepository(context), new StudentRepository(context), new LinkingRepository(context), new OfferFileRepository(context),
            new CorrectionRepository(context), new AccountRepository(context), new UnitOfWork(context), user, Db.Clock, Grid(context), new EfGridQueryExecutor());
        return await act(service);
    }

    public async Task<T> Linking<T>(FakeCurrentUser user, Func<ILinkingService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        var workItems = new WorkItemRepository(context);
        var service = new LinkingService(
            new LinkingRepository(context), workItems, new WorkItemFactory(workItems, Db.Clock), new UnitOfWork(context), user, Db.AuditContext, Db.Clock);
        return await act(service);
    }

    public async Task<T> Records<T>(FakeCurrentUser user, Func<IStudentRecordService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        var service = new StudentRecordService(
            new StudentRepository(context), new LinkingRepository(context), new AccountRepository(context), new UnitOfWork(context), user,
            Db.AuditContext, Db.Clock);
        return await act(service);
    }

    public async Task<T> StudentManage<T>(FakeCurrentUser user, Func<IStudentManageService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        var students = new StudentRepository(context);
        var records = new StudentRecordService(
            students, new LinkingRepository(context), new AccountRepository(context), new UnitOfWork(context), user, Db.AuditContext, Db.Clock);
        var service = new StudentManageService(
            students, records, new InvitationRepository(context), new StudentImportRepository(context), new UnitOfWork(context), user,
            Db.AuditContext, Db.Clock);
        return await act(service);
    }

    /// <summary>The signing settings of the test tokens; "View as student" tokens are checked against them.</summary>
    public static readonly JwtSettings Jwt = new()
    {
        Key = "unit-test-signing-key-0123456789-abcdefghij",
        Issuer = "MyMassFuture",
        Audience = "MyMassFuture.Apps",
    };

    /// <summary>Resend confirmation and View as student; emails go to <paramref name="email"/>.</summary>
    public async Task<T> Actions<T>(FakeCurrentUser user, INotificationSender email, Func<IStudentActionService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        var service = new StudentActionService(
            new StudentRepository(context), new ClaimRepository(context), new EmailComposer(new ContentRepository(context)), email,
            new TokenService(Options.Create(Jwt), Db.Clock),
            Options.Create(new AppLinkSettings { PortalUrl = ClaimServices.PortalUrl, ConsoleUrl = "https://console.example.test" }),
            new UnitOfWork(context), user, Db.AuditContext, Db.Clock, NullLogger<StudentActionService>.Instance);
        return await act(service);
    }

    /// <summary>The Audit Log grid over a new context.</summary>
    public async Task<T> Audit<T>(FakeCurrentUser user, Func<IAuditService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        return await act(new AuditService(new AuditRepository(context), Grid(context), user));
    }

    /// <summary>The standard reports over a new context.</summary>
    public async Task<T> Reports<T>(FakeCurrentUser user, Func<IReportService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        return await act(new ReportService(
            new ReportRepository(context), new OverviewRepository(context), new ReferenceRepository(context), SavedReports(context, user),
            new UnitOfWork(context), user, Db.AuditContext, Db.Clock));
    }

    /// <summary>The report builder over a new context.</summary>
    public async Task<T> Builder<T>(FakeCurrentUser user, Func<IReportBuilderService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        return await act(new ReportBuilderService(Catalog(context), new EfGridQueryExecutor(), new UnitOfWork(context), user, Db.AuditContext, Db.Clock));
    }

    /// <summary>Saved reports over a new context.</summary>
    public async Task<T> Saved<T>(FakeCurrentUser user, Func<ISavedReportService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        return await act(SavedReports(context, user));
    }

    private SavedReportService SavedReports(TestDbContext context, FakeCurrentUser user) =>
        new(new SavedReportRepository(context), Catalog(context), new UnitOfWork(context), user);

    private ReportDatasetCatalog Catalog(TestDbContext context) =>
        new(new StudentRepository(context), new OfferFileRepository(context), new ClaimRepository(context), new DeliveryRepository(context),
            new WorkItemRepository(context), Db.Clock);

    public async Task<T> Tabs<T>(FakeCurrentUser user, Func<IStudent360Service, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        var service = new Student360Service(
            new StudentRepository(context), new OfferFileRepository(context), new ProfileRepository(context), new ReferenceRepository(context),
            new RecordsRepository(context), new AccountRepository(context), new UnitOfWork(context), user, Db.AuditContext, Db.Clock, Grid(context));
        return await act(service);
    }

    public async Task<T> Corrections<T>(FakeCurrentUser user, Func<ICorrectionService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        var service = new CorrectionService(
            new CorrectionRepository(context), new StudentRepository(context), new RecordsRepository(context), new AccountRepository(context), new UnitOfWork(context), user,
            Db.AuditContext, Db.Clock, Grid(context), new EfGridQueryExecutor());
        return await act(service);
    }

    public async Task<T> ConsoleOffers<T>(FakeCurrentUser user, Func<IConsoleOfferService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        var service = new ConsoleOfferService(
            new OfferFileRepository(context), new ReferenceRepository(context), new RecordsRepository(context), new UnitOfWork(context), user, Db.AuditContext, Db.Clock, Grid(context),
            new EfGridQueryExecutor());
        return await act(service);
    }

    public async Task<T> Institutions<T>(FakeCurrentUser user, Func<IInstitutionDetailService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        var service = new InstitutionDetailService(
            new InstitutionRepository(context), new ReferenceDataRepository(context), new ReferenceRepository(context), new OfferFileRepository(context),
            new ClaimRepository(context), new EfGridQueryExecutor(), Grid(context), user);
        return await act(service);
    }

    public async Task<T> Reference<T>(FakeCurrentUser user, Func<IReferenceDataService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        var service = new ReferenceDataService(
            new ReferenceDataRepository(context), new EfGridQueryExecutor(), Grid(context), new UnitOfWork(context), user, Db.AuditContext);
        return await act(service);
    }

    public async Task<T> DocumentTemplates<T>(FakeCurrentUser user, IDocumentRenderer renderer, Func<IDocumentTemplateService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        var service = new DocumentTemplateService(
            new DocumentTemplateRepository(context), new MergeSourceRepository(context), new ReferenceRepository(context), renderer, Storage, new UnitOfWork(context), user, Db.Clock,
            Options.Create(new AppLinkSettings { PortalUrl = PortalUrl, ConsoleUrl = ConsoleUrl }), NullLogger<DocumentTemplateService>.Instance);
        return await act(service);
    }

    /// <summary>The Demo menu (outbox and Reset demo) over a new context; <paramref name="demoEnabled"/> is the Demo:Enabled switch.</summary>
    public async Task<T> Demo<T>(FakeCurrentUser user, Func<IDemoService, Task<T>> act, bool demoEnabled = true)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        return await act(new DemoService(
            new OutboxRepository(context), new DemoResetter(context, Db.AuditContext, Db.Clock, NullLogger<DemoResetter>.Instance),
            new FakeAppEnvironment { DemoEnabled = demoEnabled }, user, Db.AuditContext, Db.Clock, Grid(context)));
    }

    public GridService Grid(TestDbContext context) => new(new EfGridQueryExecutor(), Db.AuditContext, new UnitOfWork(context), Db.Clock);

    public async Task<T> Query<T>(Func<TestDbContext, Task<T>> query)
    {
        await using var context = Db.NewContext();
        return await query(context);
    }

    public Task<Guid> StudentIdAsync(string sasid) => Query(db => db.Students.Where(s => s.Sasid == sasid).Select(s => s.Id).SingleAsync());

    public Task<Guid> OfferFileIdAsync(int version) => Query(db => db.OfferFiles.Where(f => f.Version == version).Select(f => f.Id).SingleAsync());
}
