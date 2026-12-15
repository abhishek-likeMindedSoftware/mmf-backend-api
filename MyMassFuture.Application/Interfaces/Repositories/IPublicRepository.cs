using MyMassFuture.Shared.DTOs.Public;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>What the signed-out pages read: published content blocks, the current term, participating colleges, support contacts.</summary>
public interface IPublicRepository
{
    /// <summary>The Published version of the block <paramref name="key"/> in exactly <paramref name="language"/>, or null.</summary>
    Task<ContentBlockDto?> GetPublishedBlockAsync(string key, string language, CancellationToken cancellationToken);

    /// <summary>The current term, or the latest one when none is marked current; null when there is none.</summary>
    Task<TermDto?> GetCurrentTermAsync(CancellationToken cancellationToken);

    /// <summary>Active, participating colleges grouped by segment, each segment in name order.</summary>
    Task<IReadOnlyList<LandingSegmentDto>> GetLandingSegmentsAsync(CancellationToken cancellationToken);

    Task<SupportDto?> GetSupportAsync(CancellationToken cancellationToken);
}
