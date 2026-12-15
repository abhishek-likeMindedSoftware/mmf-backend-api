using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Application.Services.Linking;
using MyMassFuture.Application.Services.OfferFiles;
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

    public InMemoryFileStorage Storage { get; } = new();

    public void Dispose() => Db.Dispose();

    public async Task SeedAsync()
    {
        await using var db = Db.NewContext();
        await SeedTestHost.Seeder(db, Db.AuditContext, Db.Clock, SeedTestHost.Settings()).SeedAsync();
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
            new OfferFileRepository(context), new ReferenceRepository(context), workItems, new WorkItemFactory(workItems, Db.Clock),
            Storage, new UnitOfWork(context), user, Db.Clock, Grid(context));
        return await act(service);
    }

    public async Task<T> WorkItems<T>(FakeCurrentUser user, Func<IWorkItemService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        var service = new WorkItemService(
            new WorkItemRepository(context), new StudentRepository(context), new LinkingRepository(context), new OfferFileRepository(context),
            new AccountRepository(context), new UnitOfWork(context), user, Db.Clock, Grid(context), new EfGridQueryExecutor());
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

    public async Task<T> Tabs<T>(FakeCurrentUser user, Func<IStudent360Service, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        var service = new Student360Service(
            new StudentRepository(context), new OfferFileRepository(context), new ProfileRepository(context), new ReferenceRepository(context),
            new UnitOfWork(context), user, Db.AuditContext, Db.Clock, Grid(context));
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

    public GridService Grid(TestDbContext context) => new(new EfGridQueryExecutor(), Db.AuditContext, new UnitOfWork(context), Db.Clock);

    public async Task<T> Query<T>(Func<TestDbContext, Task<T>> query)
    {
        await using var context = Db.NewContext();
        return await query(context);
    }

    public Task<Guid> StudentIdAsync(string sasid) => Query(db => db.Students.Where(s => s.Sasid == sasid).Select(s => s.Id).SingleAsync());

    public Task<Guid> OfferFileIdAsync(int version) => Query(db => db.OfferFiles.Where(f => f.Version == version).Select(f => f.Id).SingleAsync());
}
