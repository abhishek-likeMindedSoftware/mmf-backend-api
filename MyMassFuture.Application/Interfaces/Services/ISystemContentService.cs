using MyMassFuture.Application.Models.Content;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Content;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Seed missing system content (DHE_CONSOLE_PLAN.md section 8.3, Administration; Super Administrators only): adds the content
/// blocks, acknowledgments, consents, email templates, field policies, identity questions and task templates the code ships
/// with that the database does not have yet. Safe in every environment: it never adds students, accounts, offers or other demo data.
/// </summary>
public interface ISystemContentService
{
    Task<ServiceResult<SeedSystemContentResultDto>> SeedMissingAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Adds the missing system content rows and saves them, with the caller's audit reason and action, in one save. Implemented
/// next to the seed, which owns the content definitions.
/// </summary>
public interface ISystemContentSeeder
{
    /// <summary>Adds what is missing; returns how many rows of each kind were added, zero included.</summary>
    Task<IReadOnlyList<SeededContent>> AddMissingAsync(CancellationToken cancellationToken);
}
