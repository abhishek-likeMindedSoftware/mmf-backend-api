using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Application.Services.Profiles;
using MyMassFuture.Application.Services.Students;
using MyMassFuture.Application.Services.Users;
using MyMassFuture.Application.Tests.Data;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Application.Tests.Seeding;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Profiles;

/// <summary>
/// The demo seed (with the B7a profile templates) on SQLite, and the profile services over a new context per call,
/// as one API request would build them.
/// </summary>
internal sealed class ProfileTestHost : IDisposable
{
    public SqliteTestDb Db { get; } = new();

    public static FakeCurrentUser Administrator(string role = RoleConstants.ProgramAdministrator) =>
        FakeCurrentUser.Staff("erin.walsh@example.org", role);

    public static FakeCurrentUser Analyst() => FakeCurrentUser.Staff("luis.ortega@example.org", RoleConstants.OperationsAnalyst);

    public static FakeCurrentUser College(Guid institutionId) => new()
    {
        IsAuthenticated = true,
        UserId = Guid.NewGuid(),
        UserName = "dana.kim@example.org",
        Roles = [RoleConstants.InstitutionUser],
        App = AppNames.Console,
        InstitutionId = institutionId,
        ActorType = ActorType.Institution,
        ActorId = "institution:dana.kim@example.org",
    };

    public async Task SeedAsync()
    {
        await using var db = Db.NewContext();
        await SeedTestHost.Seeder(db, Db.AuditContext, Db.Clock, SeedTestHost.Settings()).SeedAsync();
    }

    public async Task<T> Templates<T>(FakeCurrentUser user, Func<IProfileTemplateService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        var service = new ProfileTemplateService(
            new ProfileRepository(context), new ReferenceRepository(context), new UnitOfWork(context), user, Db.AuditContext, Db.Clock, Grid(context));
        return await act(service);
    }

    /// <summary>The grid engine over one context, as one API request builds it.</summary>
    public GridService Grid(TestDbContext context) => new(new EfGridQueryExecutor(), Db.AuditContext, new UnitOfWork(context), Db.Clock);

    public async Task<T> Students<T>(FakeCurrentUser user, Func<IStudentGridService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        return await act(new StudentGridService(new StudentRepository(context), Grid(context), user));
    }

    public async Task<T> Users<T>(FakeCurrentUser user, Func<IUserGridService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        return await act(new UserGridService(new AccountRepository(context), Grid(context), user));
    }

    public async Task<T> Library<T>(FakeCurrentUser user, Func<IProfileLibraryService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        var service = new ProfileLibraryService(new ProfileRepository(context), new ReferenceRepository(context), new UnitOfWork(context), Db.AuditContext);
        return await act(service);
    }

    public async Task<T> Lookups<T>(FakeCurrentUser user, Func<IConsoleLookupService, Task<T>> act)
    {
        Db.CurrentUser = user;
        await using var context = Db.NewContext();
        return await act(new ConsoleLookupService(new ReferenceRepository(context), new AccountRepository(context), user));
    }

    public async Task<T> Query<T>(Func<TestDbContext, Task<T>> query)
    {
        await using var context = Db.NewContext();
        return await query(context);
    }

    public Task<Guid> TemplateIdAsync(string code, int version) =>
        Query(db => db.ProfileTemplates.Where(t => t.Code == code && t.Version == version).Select(t => t.Id).SingleAsync());

    public Task<Guid> SectionIdAsync(string key) =>
        Query(db => db.ProfileSections.Where(s => s.SectionKey == key).Select(s => s.Id).SingleAsync());

    public Task<Guid> QuestionIdAsync(string key) =>
        Query(db => db.ProfileQuestions.Where(q => q.QuestionKey == key).Select(q => q.Id).SingleAsync());

    public Task<Guid> InstitutionIdAsync(string code) =>
        Query(db => db.Institutions.Where(i => i.Code == code).Select(i => i.Id).SingleAsync());

    public void Dispose() => Db.Dispose();
}
