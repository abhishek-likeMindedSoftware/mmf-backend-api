using Microsoft.Extensions.Logging;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Content;
using MyMassFuture.Infrastructure.Data;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>
/// Seed missing system content: the rows of <see cref="ContentSeed"/> (content blocks, acknowledgments, consents, email templates,
/// field policies, identity questions, task templates) that the database does not have, added in one save. Rows that are there,
/// deleted ones included, are never changed. Nothing else from the demo seed (students, accounts, offers) is ever added, so it is
/// safe in Production.
/// </summary>
public sealed class SystemContentSeeder : ISystemContentSeeder
{
    private readonly MyMassFutureDbContext _db;
    private readonly IClock _clock;
    private readonly ILogger<SystemContentSeeder> _logger;

    public SystemContentSeeder(MyMassFutureDbContext db, IClock clock, ILogger<SystemContentSeeder> logger)
    {
        _db = db;
        _clock = clock;
        _logger = logger;
    }

    public async Task<IReadOnlyList<SeededContent>> AddMissingAsync(CancellationToken cancellationToken)
    {
        var seeded = await ContentSeed.AddMissingAsync(_db, _clock.UtcNow, cancellationToken);

        // Always saved, so the caller's audit action is written even when nothing was missing.
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Seed missing system content added {Count} rows ({Kinds}).",
            seeded.Sum(s => s.Added), string.Join(", ", seeded.Select(s => $"{s.Kind} {s.Added}")));
        return seeded;
    }
}
