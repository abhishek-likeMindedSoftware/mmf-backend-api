using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Content;

namespace MyMassFuture.Application.Services.Content;

/// <inheritdoc cref="ISystemContentService"/>
public sealed class SystemContentService : ISystemContentService
{
    public const string AuditSeed = "System.SeedContent";
    public const string AuditEntityName = "SystemContent";
    public const string SeedReason = "Seed missing system content";

    private const string NoSuperAdmin = "Only a Super Administrator can seed system content.";

    private readonly ISystemContentSeeder _seeder;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly IClock _clock;

    public SystemContentService(ISystemContentSeeder seeder, ICurrentUser currentUser, IAuditContext auditContext, IClock clock)
    {
        _seeder = seeder;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _clock = clock;
    }

    public async Task<ServiceResult<SeedSystemContentResultDto>> SeedMissingAsync(CancellationToken cancellationToken)
    {
        if (!ConsoleCaller.IsSuperAdministrator(_currentUser))
        {
            return ServiceResult<SeedSystemContentResultDto>.Forbidden(NoSuperAdmin);
        }

        // The seeder saves once; this reason and action go with that save, so a run that adds nothing is audited too.
        _auditContext.Reason = SeedReason;
        _auditContext.AddAction(AuditSeed, AuditEntityName, Guid.Empty);
        var seeded = await _seeder.AddMissingAsync(cancellationToken);

        var changes = seeded
            .Where(s => s.Added > 0)
            .Select(s => $"{s.Kind}: {s.Added} added.")
            .ToList();
        var added = seeded.Sum(s => s.Added);
        var message = added == 0 ? "Nothing was missing, so nothing was added." : "The missing system content was added.";
        return ServiceResult<SeedSystemContentResultDto>.Ok(new SeedSystemContentResultDto(_clock.UtcNow, added, changes), message);
    }
}
