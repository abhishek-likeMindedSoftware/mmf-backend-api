using Bogus;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Infrastructure.Services;
using MyMassFuture.Shared.DTOs;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>What a seed run did.</summary>
public enum SeedOutcome
{
    /// <summary><c>Seed:Enabled</c> is false.</summary>
    Disabled,

    /// <summary>The environment is not Development or Demo, where synthetic data is never loaded.</summary>
    NotAllowedInEnvironment,

    /// <summary>The database is not at the latest migration. The seed never applies migrations.</summary>
    PendingMigrations,

    /// <summary>The database already holds every stage of the demo data, so nothing was added.</summary>
    AlreadySeeded,

    /// <summary><c>Seed:DemoPassword</c> is missing or does not meet the password rule.</summary>
    InvalidDemoPassword,

    /// <summary>The seed CSV folder was not found.</summary>
    DataNotFound,

    /// <summary>The demo data was loaded.</summary>
    Seeded,
}

/// <summary>
/// Loads the demo data when <c>Seed:Enabled</c> is true (06-seed-data.md, MASTER_PLAN.md section 13), in stages that each run
/// only when their tables are empty: the base stage (reference data, content, accounts, the class of 2027 and the profile
/// templates), then the offer files with their offers (B5), then the work queue (B6), then the DOCX document templates, then the data sources (C7). A database seeded before a stage existed
/// gets just the new stages, and small repairs bring older base data up to date (persona accounts, the <c>claim_next_steps</c> history,
/// missing system content (<c>ContentSeed.AddMissingAsync</c>), the student record questions of <c>student_profile</c>). One run is one transaction, so a failure adds nothing. Every row is audited with the reason
/// <see cref="AuditReason"/>, as the system, or as the staff persona the demo says did it.
/// </summary>
public sealed class DatabaseSeeder
{
    /// <summary>The Bogus random seed, fixed so every run produces the same people.</summary>
    public const int RandomSeed = 2027;

    public const string AuditReason = "Demo data seed";

    private const string DefaultDataFolder = "Documents/seed";
    private const string MarkerFile = "institutions.csv";

    private readonly MyMassFutureDbContext _db;
    private readonly IAuditContext _auditContext;
    private readonly IPasswordHasher<AppUser> _passwordHasher;
    private readonly IClock _clock;
    private readonly IFileStorage _storage;
    private readonly IDocumentRenderer _renderer;
    private readonly IHostEnvironment _environment;
    private readonly SeedSettings _settings;
    private readonly ILogger<DatabaseSeeder> _logger;

    public DatabaseSeeder(
        MyMassFutureDbContext db,
        IAuditContext auditContext,
        IPasswordHasher<AppUser> passwordHasher,
        IClock clock,
        IFileStorage storage,
        IDocumentRenderer renderer,
        IHostEnvironment environment,
        IOptions<SeedSettings> settings,
        ILogger<DatabaseSeeder> logger)
    {
        _db = db;
        _auditContext = auditContext;
        _passwordHasher = passwordHasher;
        _clock = clock;
        _storage = storage;
        _renderer = renderer;
        _environment = environment;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task<SeedOutcome> SeedAsync(CancellationToken cancellationToken = default)
    {
        if (!_settings.Enabled)
        {
            _logger.LogInformation("Seed:Enabled is false, so the demo data seed did not run.");
            return SeedOutcome.Disabled;
        }

        if (!AppEnvironment.IsDemoAllowed(_environment))
        {
            _logger.LogError("Seed:Enabled is true in the {Environment} environment. The demo data loads only in Development and Demo.",
                _environment.EnvironmentName);
            return SeedOutcome.NotAllowedInEnvironment;
        }

        if (_db.Database.IsSqlServer())
        {
            var pending = (await _db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
            if (pending.Count > 0)
            {
                _logger.LogError("The database has {Count} pending migrations ({Migrations}). Apply them with Update-Database, then run the seed again.",
                    pending.Count, string.Join(", ", pending));
                return SeedOutcome.PendingMigrations;
            }
        }

        // Soft-deleted rows count: a stage that ran once never runs again.
        var needsBase = !await _db.Institutions.IgnoreQueryFilters().AnyAsync(cancellationToken);
        var needsOffers = needsBase || !await _db.OfferFiles.IgnoreQueryFilters().AnyAsync(cancellationToken);
        var needsWorkItems = needsBase || !await _db.WorkQueueItems.IgnoreQueryFilters().AnyAsync(cancellationToken);
        var needsProfiles = needsBase || await InstitutionProfileSeed.IsNeededAsync(_db, cancellationToken);
        var needsClaimForm = needsBase || await ClaimFormSeed.IsNeededAsync(_db, cancellationToken);
        var needsImages = needsBase || await InstitutionImageSeed.IsNeededAsync(_db, cancellationToken);
        var needsRecords = needsBase || needsOffers || await RecordsSeed.IsNeededAsync(_db, cancellationToken);
        var needsDocumentTemplates = needsBase || !await _db.DocumentTemplates.IgnoreQueryFilters().AnyAsync(cancellationToken);
        var needsCorrections = needsBase || needsWorkItems || await CorrectionSeed.IsNeededAsync(_db, cancellationToken);
        var needsDeliveries = _settings.DemoDeliveries && (needsBase || await DeliverySeed.IsNeededAsync(_db, cancellationToken));
        var needsDataSources = needsBase || await DataSourceSeed.IsNeededAsync(_db, cancellationToken);
        var needsSavedReports = needsBase || await SavedReportSeed.IsNeededAsync(_db, cancellationToken);

        // Every run checks the password: the persona accounts always sign in with the current Seed:DemoPassword.
        var demoPassword = _settings.DemoPassword ?? string.Empty;
        if (string.IsNullOrWhiteSpace(demoPassword) || !DemoPersonas.All.All(p => AccountRules.IsStrongPassword(demoPassword, p.Email)))
        {
            _logger.LogError("Seed:DemoPassword is missing or too weak (at least 10 characters with a letter and a digit). "
                + "Set it in user secrets: dotnet user-secrets set \"Seed:DemoPassword\" \"<password>\" --project MyMassFuture.Api");
            return SeedOutcome.InvalidDemoPassword;
        }

        var dataDirectory = ResolveDataDirectory();
        if (dataDirectory is null)
        {
            _logger.LogError("The seed CSV folder was not found. Set Seed:DataDirectory, or run from inside the repository so {Folder} can be found.",
                DefaultDataFolder);
            return SeedOutcome.DataNotFound;
        }

        _logger.LogInformation("Loading the demo data from {DataDirectory}.", dataDirectory);
        var personasChanged = 0;
        var contentRepaired = false;
        var contentAdded = false;
        var profileRepaired = false;
        var strategy = _db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async ct =>
        {
            // A retry starts again from nothing, with the same random seed.
            _db.ChangeTracker.Clear();
            await using var transaction = await _db.Database.BeginTransactionAsync(ct);
            personasChanged = 0;
            contentRepaired = false;
            contentAdded = false;
            profileRepaired = false;
            if (needsBase)
            {
                await LoadAsync(dataDirectory, demoPassword, ct);
            }
            else
            {
                personasChanged = await new PersonaAccountSeed(_db, _passwordHasher, _logger, _clock.UtcNow).SyncAsync(demoPassword, ct);
                await SaveAsync(ct);
                contentRepaired = await ContentSeed.RepairClaimNextStepsHistoryAsync(_db, SaveAsync, _clock.UtcNow, ct);
                contentAdded = (await ContentSeed.AddMissingAsync(_db, _clock.UtcNow, ct)).Any(s => s.Added > 0);
                await SaveAsync(ct);
                profileRepaired = await ProfileTemplateSeed.AddMissingStudentRecordQuestionsAsync(_db, ct);
                await SaveAsync(ct);
            }

            if (needsProfiles)
            {
                await InstitutionProfileSeed.AddAsync(_db, ct);
                await SaveAsync(ct);
            }

            if (needsImages)
            {
                await InstitutionImageSeed.AddAsync(_db, ct);
                await SaveAsync(ct);
            }

            if (needsClaimForm)
            {
                await ClaimFormSeed.AddAsync(_db, _clock.UtcNow, ct);
                await SaveAsync(ct);
            }

            if (needsOffers)
            {
                await new OfferSeed(_db, _auditContext, _storage, SaveAsync, dataDirectory, _clock.UtcNow).AddAsync(ct);
            }

            if (needsWorkItems)
            {
                await new WorkItemSeed(_db, _clock.EasternToday).AddAsync(SaveAsync, ct);
            }

            if (needsCorrections)
            {
                await CorrectionSeed.AddAsync(_db, _clock.EasternToday, SaveAsync, ct);
            }

            if (needsRecords)
            {
                await RecordsSeed.AddAsync(_db, _clock.UtcNow, ct);
            }

            if (needsDocumentTemplates)
            {
                await DocumentTemplateSeed.AddAsync(_db, _renderer, _storage, _clock.UtcNow, ct);
                await SaveAsync(ct);
            }

            if (needsDeliveries)
            {
                await new DeliverySeed(_db, _clock).AddAsync(SaveAsync, ct);
            }

            // After the offer files and deliveries: the run history is built from them.
            if (needsDataSources)
            {
                await DataSourceSeed.AddAsync(_db, _clock.UtcNow, ct);
                await SaveAsync(ct);
            }

            if (needsSavedReports)
            {
                await SavedReportSeed.AddAsync(_db, ct);
                await SaveAsync(ct);
            }

            await transaction.CommitAsync(ct);
        }, cancellationToken);

        if (!needsBase && !needsOffers && !needsWorkItems && !needsCorrections && !needsProfiles && !needsClaimForm && !needsImages && !needsRecords && !needsDocumentTemplates && !needsDeliveries && !needsDataSources && !needsSavedReports)
        {
            if (contentRepaired)
            {
                _logger.LogInformation("The content block {Key} was given its version history (version 1 Retired, version 2 Published).",
                    ContentBlockKeys.ClaimNextSteps);
            }

            if (profileRepaired)
            {
                _logger.LogInformation("The student_profile sections Identity, School and Contact were given every student record question.");
            }

            if (contentAdded)
            {
                _logger.LogInformation("System content the code ships with and the database did not have was added.");
            }

            if (personasChanged == 0 && !contentRepaired && !contentAdded && !profileRepaired)
            {
                _logger.LogInformation("The database already holds the demo data and every persona account is ready, so the seed changed nothing.");
                return SeedOutcome.AlreadySeeded;
            }

            _logger.LogInformation("The database already holds the demo data; {Count} persona accounts were created or given the current demo password.",
                personasChanged);
            return SeedOutcome.Seeded;
        }

        _logger.LogInformation(
            "Demo data loaded: {Institutions} institutions, {Students} students, {Accounts} accounts, {OfferFiles} offer files, {Offers} offers, {WorkItems} work items.",
            await _db.Institutions.CountAsync(cancellationToken),
            await _db.Students.CountAsync(cancellationToken),
            await _db.AppUsers.CountAsync(cancellationToken),
            await _db.OfferFiles.CountAsync(cancellationToken),
            await _db.Offers.CountAsync(cancellationToken),
            await _db.WorkQueueItems.CountAsync(cancellationToken));
        return SeedOutcome.Seeded;
    }

    private async Task LoadAsync(string dataDirectory, string demoPassword, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var random = new Random(RandomSeed);
        var faker = new Faker("en") { Random = new Randomizer(RandomSeed) };

        var reference = await ReferenceDataSeed.AddAsync(_db, dataDirectory, random, cancellationToken);
        await SaveAsync(cancellationToken);

        ContentSeed.Add(_db, now);
        await SaveAsync(cancellationToken);

        var accounts = new SeedAccounts(_db, _passwordHasher, demoPassword, now);
        AccountSeed.Add(accounts, reference, faker);
        new StudentSeed(_db, accounts, reference, faker, now, _settings.GeneratedStudentAccounts).Add();
        await SaveAsync(cancellationToken);

        await ProfileTemplateSeed.AddAsync(_db, now, cancellationToken);
        await SaveAsync(cancellationToken);
    }

    private Task<int> SaveAsync(CancellationToken cancellationToken)
    {
        // The audit context clears the reason after every save.
        _auditContext.Reason = AuditReason;
        return _db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// <c>Seed:DataDirectory</c> (absolute or relative to the content root), or else <c>Documents/seed</c> found in the
    /// content root, the app folder or one of their parents.
    /// </summary>
    private string? ResolveDataDirectory()
    {
        if (!string.IsNullOrWhiteSpace(_settings.DataDirectory))
        {
            var configured = Path.GetFullPath(_settings.DataDirectory, _environment.ContentRootPath);
            return File.Exists(Path.Combine(configured, MarkerFile)) ? configured : null;
        }

        foreach (var start in new[] { _environment.ContentRootPath, AppContext.BaseDirectory })
        {
            for (var folder = new DirectoryInfo(start); folder is not null; folder = folder.Parent)
            {
                var candidate = Path.Combine(folder.FullName, DefaultDataFolder);
                if (File.Exists(Path.Combine(candidate, MarkerFile)))
                {
                    return Path.GetFullPath(candidate);
                }
            }
        }

        return null;
    }
}
