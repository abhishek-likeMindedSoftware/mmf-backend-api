using System.Collections.Concurrent;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Auditing;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data.Configurations;
using MyMassFuture.Infrastructure.Data.Conventions;

namespace MyMassFuture.Infrastructure.Data;

/// <summary>
/// The one DbContext (SQL Server). Adapted from axcces-manager <c>AxccesHubDbContext</c>: the <c>SaveChanges</c>
/// override stamps <see cref="BaseEntity"/> audit fields from <see cref="ICurrentUser"/> and <see cref="IClock"/>
/// (the caller's <c>AppUser.Id</c>, null for the system) and writes an <see cref="AuditLog"/> row for every entity
/// change in the same transaction (MASTER_PLAN.md section 4, 03-business-rules.md section 11). Like axcces-manager,
/// nothing is hard deleted: a removed entity is saved as a soft delete and hidden by a global query filter. The XAF
/// branches and history capture are left behind.
/// </summary>
public class MyMassFutureDbContext : DbContext
{
    public const int EnumMaxLength = 40;

    /// <summary>The length of <c>AuditLog.OldValue</c> and <c>NewValue</c>; longer values are cut.</summary>
    public const int AuditValueMaxLength = 1000;

    /// <summary>The filter a unique index gets so a soft-deleted row never blocks a new one with the same values.</summary>
    public const string NotDeletedFilter = "[IsDeleted] = 0";

    private static readonly HashSet<string> StampProperties =
    [
        nameof(BaseEntity.CreatedAt), nameof(BaseEntity.CreatedById), nameof(BaseEntity.UpdatedAt), nameof(BaseEntity.UpdatedById),
        nameof(BaseEntity.IsDeleted), nameof(BaseEntity.DeletedAt), nameof(BaseEntity.DeletedById),
    ];

    private static readonly ConcurrentDictionary<Type, bool> NotAuditedTypes = new();
    private static readonly ConcurrentDictionary<PropertyInfo, AuditPropertyRule> PropertyRules = new();

    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IAuditContext _auditContext;

    // Outside a request there is no correlation id; one per context keeps a unit of work's rows together.
    private readonly string _fallbackCorrelationId = Guid.NewGuid().ToString("N");

    // Audit rows added by a save that then failed; removed before the next attempt so they are not written twice.
    private readonly List<AuditLog> _unsavedAuditRows = [];

    // The entities this save turns from a delete into a soft delete: audited as {Entity}.Deleted.
    private readonly HashSet<BaseEntity> _softDeleted = new(ReferenceEqualityComparer.Instance);

    public MyMassFutureDbContext(
        DbContextOptions<MyMassFutureDbContext> options, ICurrentUser currentUser, IClock clock, IAuditContext auditContext)
        : base(options)
    {
        _currentUser = currentUser;
        _clock = clock;
        _auditContext = auditContext;
    }

    // 1. Reference and program setup
    public DbSet<Institution> Institutions => Set<Institution>();
    public DbSet<Program> Programs => Set<Program>();
    public DbSet<InterestArea> InterestAreas => Set<InterestArea>();
    public DbSet<Term> Terms => Set<Term>();
    public DbSet<HighSchool> HighSchools => Set<HighSchool>();
    public DbSet<ProgramSetting> ProgramSettings => Set<ProgramSetting>();
    public DbSet<LookupCategory> LookupCategories => Set<LookupCategory>();
    public DbSet<LookupValue> LookupValues => Set<LookupValue>();

    // 2. Student profile
    public DbSet<Student> Students => Set<Student>();
    public DbSet<FieldPolicy> FieldPolicies => Set<FieldPolicy>();
    public DbSet<ProfileChangeRequest> ProfileChangeRequests => Set<ProfileChangeRequest>();
    public DbSet<StudentPreference> StudentPreferences => Set<StudentPreference>();
    public DbSet<Guardian> Guardians => Set<Guardian>();
    public DbSet<GuardianAccess> GuardianAccesses => Set<GuardianAccess>();

    // 3. Identity and linking
    public DbSet<LinkAttempt> LinkAttempts => Set<LinkAttempt>();
    public DbSet<IdentityQuestion> IdentityQuestions => Set<IdentityQuestion>();

    // 4. Offers
    public DbSet<Offer> Offers => Set<Offer>();
    public DbSet<OfferCost> OfferCosts => Set<OfferCost>();
    public DbSet<AidItem> AidItems => Set<AidItem>();
    public DbSet<OfferStudentAction> OfferStudentActions => Set<OfferStudentAction>();
    public DbSet<AffordabilityPlan> AffordabilityPlans => Set<AffordabilityPlan>();

    // 5. Claims
    public DbSet<Claim> Claims => Set<Claim>();
    public DbSet<ClaimAcknowledgment> ClaimAcknowledgments => Set<ClaimAcknowledgment>();
    public DbSet<ClaimProgram> ClaimPrograms => Set<ClaimProgram>();
    public DbSet<ClaimConsent> ClaimConsents => Set<ClaimConsent>();
    public DbSet<ConsentRequest> ConsentRequests => Set<ConsentRequest>();
    public DbSet<ClaimEvent> ClaimEvents => Set<ClaimEvent>();

    // 6. Delivery to institutions
    public DbSet<InstitutionChannel> InstitutionChannels => Set<InstitutionChannel>();
    public DbSet<Delivery> Deliveries => Set<Delivery>();
    public DbSet<DeliveryAttempt> DeliveryAttempts => Set<DeliveryAttempt>();

    // 7. Tasks and documents
    public DbSet<TaskTemplate> TaskTemplates => Set<TaskTemplate>();
    public DbSet<StudentTask> StudentTasks => Set<StudentTask>();
    public DbSet<DocumentRequest> DocumentRequests => Set<DocumentRequest>();
    public DbSet<StudentDocument> StudentDocuments => Set<StudentDocument>();

    // 8. Messages and notifications
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<NotificationLog> NotificationLogs => Set<NotificationLog>();
    public DbSet<StudentInvitation> StudentInvitations => Set<StudentInvitation>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
    public DbSet<MessageThread> MessageThreads => Set<MessageThread>();
    public DbSet<Message> Messages => Set<Message>();

    // 9. Content and rules
    public DbSet<ContentBlock> ContentBlocks => Set<ContentBlock>();
    public DbSet<AcknowledgmentTemplate> AcknowledgmentTemplates => Set<AcknowledgmentTemplate>();
    public DbSet<ConsentTemplate> ConsentTemplates => Set<ConsentTemplate>();
    public DbSet<EmailTemplate> EmailTemplates => Set<EmailTemplate>();
    public DbSet<DocumentTemplate> DocumentTemplates => Set<DocumentTemplate>();

    // 10. Data intake and operations
    public DbSet<DataSource> DataSources => Set<DataSource>();
    public DbSet<DataSourceRun> DataSourceRuns => Set<DataSourceRun>();
    public DbSet<FieldMapping> FieldMappings => Set<FieldMapping>();
    public DbSet<OfferFile> OfferFiles => Set<OfferFile>();
    public DbSet<OfferFileRecord> OfferFileRecords => Set<OfferFileRecord>();
    public DbSet<WorkQueueItem> WorkQueueItems => Set<WorkQueueItem>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<SavedReport> SavedReports => Set<SavedReport>();

    // 11. Accounts and access
    public DbSet<AppUser> AppUsers => Set<AppUser>();
    public DbSet<AppRole> AppRoles => Set<AppRole>();
    public DbSet<AppUserRole> AppUserRoles => Set<AppUserRole>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<AuthToken> AuthTokens => Set<AuthToken>();

    // 12. Profile templates
    public DbSet<ProfileQuestion> ProfileQuestions => Set<ProfileQuestion>();
    public DbSet<ProfileSection> ProfileSections => Set<ProfileSection>();
    public DbSet<ProfileSectionQuestion> ProfileSectionQuestions => Set<ProfileSectionQuestion>();
    public DbSet<ProfileTemplate> ProfileTemplates => Set<ProfileTemplate>();
    public DbSet<ProfileTemplateSection> ProfileTemplateSections => Set<ProfileTemplateSection>();
    public DbSet<ProfileSubmission> ProfileSubmissions => Set<ProfileSubmission>();
    public DbSet<ProfileSectionEntry> ProfileSectionEntries => Set<ProfileSectionEntry>();
    public DbSet<ProfileAnswer> ProfileAnswers => Set<ProfileAnswer>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Dates are stored in UTC (datetime2) and always read back as DateTimeKind.Utc.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<UtcDateTimeConverter>();
    }

    /// <remarks>
    /// A derived context (tests) that adds entities must call <c>base.OnModelCreating</c> last, so the
    /// conventions below see its entities.
    /// </remarks>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MyMassFutureDbContext).Assembly);
        if (Database.IsSqlServer())
        {
            // Work item numbers (WQ-1042). SQLite (the service tests) has no sequences; WorkItemRepository counts there instead.
            modelBuilder.HasSequence<int>(WorkItemNumberSequence).StartsAt(WorkItemNumberStart);
            // Claim numbers (DA-2027-000123): never reused, even when a draft is discarded.
            modelBuilder.HasSequence<int>(ClaimNumberSequence).StartsAt(1);
        }

        ApplyModelConventions(modelBuilder);
    }

    /// <summary>The SQL Server sequence behind <c>Claim.ClaimNumber</c>.</summary>
    public const string ClaimNumberSequence = "ClaimNumbers";

    /// <summary>The SQL Server sequence behind <c>WorkQueueItem.Number</c>.</summary>
    public const string WorkItemNumberSequence = "WorkItemNumbers";

    /// <summary>The first work item number when the database has none (the demo seed restarts the sequence after its own items).</summary>
    public const int WorkItemNumberStart = 1001;

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        for (var pending = CascadeCollectionsToLoad(); pending.Count > 0; pending = CascadeCollectionsToLoad())
        {
            pending.ForEach(collection => collection.Load());
            ChangeTracker.CascadeChanges();
        }

        PrepareForSave();
        var result = base.SaveChanges(acceptAllChangesOnSuccess);
        CompleteSave();
        return result;
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        for (var pending = CascadeCollectionsToLoad(); pending.Count > 0; pending = CascadeCollectionsToLoad())
        {
            foreach (var collection in pending)
            {
                await collection.LoadAsync(cancellationToken);
            }

            ChangeTracker.CascadeChanges();
        }

        PrepareForSave();
        var result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        CompleteSave();
        return result;
    }

    /// <summary>
    /// The cascade collections (CascadeOnDelete, such as a section entry's answers) of entities being removed that
    /// are not loaded yet. The database cascade never runs under soft delete, so they are loaded and soft deleted
    /// with their principal; loading repeats until a removed entity has no unloaded cascade children left.
    /// </summary>
    private List<CollectionEntry> CascadeCollectionsToLoad() =>
        ChangeTracker.Entries<BaseEntity>()
            .Where(e => e.State == EntityState.Deleted)
            .SelectMany(e => e.Collections)
            .Where(c => !c.IsLoaded && c.Metadata is INavigation { ForeignKey.DeleteBehavior: DeleteBehavior.Cascade })
            .ToList();

    /// <summary>
    /// The model-wide rules: the BaseEntity key; soft delete (a query filter hiding deleted rows, and unique indexes
    /// limited to rows that are not deleted); enums stored as their names (CLAUDE.md); JSON columns (strings
    /// without a length, so nvarchar(max) on SQL Server) get an ISJSON check (02-data-model.md); and Restrict on delete unless a configuration keeps a
    /// cascade, because rows are soft deleted rather than deleted and SQL Server rejects multiple cascade paths.
    /// </summary>
    private static void ApplyModelConventions(ModelBuilder modelBuilder)
    {
        // Many-to-many join rows (StudentInterestAreas, MessageAttachments) have no enums or JSON and cascade with either side.
        foreach (var entityType in modelBuilder.Model.GetEntityTypes().Where(t => !t.IsOwned() && !t.HasSharedClrType).ToList())
        {
            var entity = modelBuilder.Entity(entityType.ClrType);

            if (typeof(BaseEntity).IsAssignableFrom(entityType.ClrType))
            {
                if (entityType.BaseType is null)
                {
                    entity.HasKey(nameof(BaseEntity.Id));
                    entity.HasQueryFilter(NotDeletedLambda(entityType.ClrType));
                }

                foreach (var index in entityType.GetDeclaredIndexes().Where(i => i.IsUnique))
                {
                    var filter = index.GetFilter();
                    index.SetFilter(string.IsNullOrEmpty(filter) ? NotDeletedFilter : $"({filter}) AND {NotDeletedFilter}");
                }
            }

            foreach (var property in entityType.GetDeclaredProperties())
            {
                var type = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
                if (type.IsEnum && property.GetValueConverter() is null)
                {
                    entity.Property(property.Name).HasConversion<string>().HasMaxLength(EnumMaxLength);
                }

                if (property.IsJson())
                {
                    entityType.AddCheckConstraint(
                        $"CK_{entityType.GetTableName()}_{property.GetColumnName()}_IsJson",
                        $"ISJSON([{property.GetColumnName()}]) = 1");
                }
            }

            foreach (var foreignKey in entityType.GetDeclaredForeignKeys())
            {
                if (foreignKey.DeleteBehavior == DeleteBehavior.Cascade
                    && foreignKey.FindAnnotation(ConfigurationExtensions.KeepCascadeAnnotation) is null)
                {
                    foreignKey.DeleteBehavior = DeleteBehavior.Restrict;
                }
            }
        }
    }

    /// <summary><c>e =&gt; !e.IsDeleted</c> for an entity type.</summary>
    private static LambdaExpression NotDeletedLambda(Type clrType)
    {
        var entity = Expression.Parameter(clrType, "e");
        return Expression.Lambda(Expression.Not(Expression.Property(entity, nameof(BaseEntity.IsDeleted))), entity);
    }

    private void PrepareForSave()
    {
        ChangeTracker.DetectChanges();
        RejectAuditLogChanges();
        SoftDeleteRemovedEntities();
        WriteAuditRows();
        StampAuditFields();
    }

    private void CompleteSave()
    {
        _unsavedAuditRows.Clear();
        _softDeleted.Clear();
        _auditContext.Clear();
    }

    /// <summary>
    /// Nothing is hard deleted: an entity a service removed (directly, or as an orphan taken out of a collection) is
    /// kept with IsDeleted, DeletedAt and DeletedById set, and only those columns are updated.
    /// </summary>
    private void SoftDeleteRemovedEntities()
    {
        _softDeleted.Clear();
        var removed = ChangeTracker.Entries<BaseEntity>().Where(e => e.State == EntityState.Deleted).ToList();
        if (removed.Count == 0)
        {
            return;
        }

        var now = _clock.UtcNow;
        var userId = _auditContext.Actor is { } actor ? actor.UserId : _currentUser.AuditUserId;
        foreach (var entry in removed)
        {
            entry.State = EntityState.Unchanged;
            entry.Property(nameof(BaseEntity.IsDeleted)).CurrentValue = true;
            entry.Property(nameof(BaseEntity.DeletedAt)).CurrentValue = now;
            entry.Property(nameof(BaseEntity.DeletedById)).CurrentValue = userId;
            _softDeleted.Add(entry.Entity);
        }
    }

    /// <summary>AuditLog is insert-only. The Initial migration's trigger enforces the same in SQL Server.</summary>
    private void RejectAuditLogChanges()
    {
        if (ChangeTracker.Entries<AuditLog>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException("AuditLog is insert-only: audit rows cannot be changed or deleted.");
        }
    }

    /// <summary>
    /// One row per created or deleted entity, one row per changed field of an updated entity, plus the explicit
    /// actions a service added through <see cref="IAuditContext"/>. Secrets are skipped; SASID and date of birth are masked.
    /// </summary>
    private void WriteAuditRows()
    {
        foreach (var stale in _unsavedAuditRows)
        {
            Entry(stale).State = EntityState.Detached;
        }

        _unsavedAuditRows.Clear();

        var entries = ChangeTracker.Entries<BaseEntity>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified)
            .Where(e => !IsNotAudited(e.Metadata.ClrType))
            .ToList();

        foreach (var entry in entries)
        {
            var entityName = entry.Metadata.ClrType.Name;
            var entityId = entry.Entity.Id;

            switch (entry.State)
            {
                case EntityState.Added:
                    _unsavedAuditRows.Add(NewAuditRow($"{entityName}.Created", entityName, entityId));
                    break;

                case EntityState.Modified when _softDeleted.Contains(entry.Entity):
                    _unsavedAuditRows.Add(NewAuditRow($"{entityName}.Deleted", entityName, entityId));
                    break;

                case EntityState.Modified:
                    AddFieldRows(entry, entityName, entityId);
                    break;
            }
        }

        foreach (var action in _auditContext.PendingActions)
        {
            _unsavedAuditRows.Add(NewAuditRow(
                action.Action, action.EntityName, action.EntityId, action.FieldName, Truncate(action.OldValue), Truncate(action.NewValue)));
        }

        AuditLogs.AddRange(_unsavedAuditRows);
    }

    private void AddFieldRows(EntityEntry<BaseEntity> entry, string entityName, Guid entityId)
    {
        foreach (var property in entry.Properties.Where(p => p.IsModified))
        {
            var clrProperty = property.Metadata.PropertyInfo;
            if (clrProperty is null || StampProperties.Contains(property.Metadata.Name))
            {
                continue;
            }

            var rule = PropertyRules.GetOrAdd(clrProperty, AuditPropertyRule.For);
            if (rule.NotAudited)
            {
                continue;
            }

            var oldValue = FormatAuditValue(property.OriginalValue, rule.Mask);
            var newValue = FormatAuditValue(property.CurrentValue, rule.Mask);
            if (string.Equals(oldValue, newValue, StringComparison.Ordinal))
            {
                continue;
            }

            _unsavedAuditRows.Add(NewAuditRow($"{entityName}.Updated", entityName, entityId, property.Metadata.Name, oldValue, newValue));
        }
    }

    private AuditLog NewAuditRow(
        string action, string entityName, Guid entityId, string? fieldName = null, string? oldValue = null, string? newValue = null) => new()
    {
        OccurredAt = _clock.UtcNow,
        ActorType = _auditContext.Actor?.ActorType ?? _currentUser.ActorType,
        ActorId = _auditContext.Actor?.ActorId ?? _currentUser.ActorId,
        ActorUserId = _auditContext.Actor is { } actor ? actor.UserId : _currentUser.AuditUserId,
        ImpersonatedUserId = _auditContext.Actor is { } acting ? acting.ImpersonatedUserId : _currentUser.IsImpersonating ? _currentUser.UserId : null,
        Action = action,
        EntityName = entityName,
        EntityId = entityId,
        FieldName = fieldName,
        OldValue = oldValue,
        NewValue = newValue,
        Reason = _auditContext.Reason,
        CorrelationId = _currentUser.CorrelationId ?? _fallbackCorrelationId,
    };

    private static bool IsNotAudited(Type type) =>
        NotAuditedTypes.GetOrAdd(type, t => t.IsDefined(typeof(NotAuditedAttribute), inherit: true));

    private static string? FormatAuditValue(object? value, AuditMaskKind? mask)
    {
        if (value is null)
        {
            return null;
        }

        var text = mask switch
        {
            AuditMaskKind.LastFour => MaskLastFour(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty),
            AuditMaskKind.YearOnly => value switch
            {
                DateOnly date => date.Year.ToString(CultureInfo.InvariantCulture),
                DateTime dateTime => dateTime.Year.ToString(CultureInfo.InvariantCulture),
                _ => "****",
            },
            _ => value switch
            {
                string s => s,
                DateTime dateTime => dateTime.ToString("O", CultureInfo.InvariantCulture),
                DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                bool b => b ? "true" : "false",
                Enum e => e.ToString(),
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString(),
            },
        };

        return Truncate(text);
    }

    private static string MaskLastFour(string value) =>
        value.Length <= 4 ? new string('*', value.Length) : new string('*', value.Length - 4) + value[^4..];

    private static string? Truncate(string? value) =>
        value is { Length: > AuditValueMaxLength } ? value[..AuditValueMaxLength] : value;

    private void StampAuditFields()
    {
        var entries = ChangeTracker.Entries<BaseEntity>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified)
            .ToList();

        if (entries.Count == 0)
        {
            return;
        }

        var now = _clock.UtcNow;
        // The real person: for a preview token this is the staff user (sub), not the student being viewed; for an
        // impersonation token the staff user (impersonator_id), not the student's account; on an anonymous endpoint it is
        // the account the service acts for (IAuditContext.ActAs).
        var userId = _auditContext.Actor is { } actor ? actor.UserId : _currentUser.AuditUserId;

        foreach (var entry in entries)
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = now;
                entry.Entity.CreatedById = userId;
                entry.Entity.UpdatedAt = null;
                entry.Entity.UpdatedById = null;
            }
            else
            {
                entry.Entity.UpdatedAt = now;
                entry.Entity.UpdatedById = userId;
                KeepOriginal(entry, nameof(BaseEntity.CreatedAt));
                KeepOriginal(entry, nameof(BaseEntity.CreatedById));
            }
        }
    }

    /// <summary>Created fields never change after insert, even if a service sets them.</summary>
    private static void KeepOriginal(EntityEntry<BaseEntity> entry, string propertyName)
    {
        var property = entry.Property(propertyName);
        property.CurrentValue = property.OriginalValue;
        property.IsModified = false;
    }

    private sealed record AuditPropertyRule(bool NotAudited, AuditMaskKind? Mask)
    {
        public static AuditPropertyRule For(PropertyInfo property) => new(
            property.IsDefined(typeof(NotAuditedAttribute), inherit: true),
            property.GetCustomAttribute<AuditMaskAttribute>(inherit: true)?.Kind);
    }
}
