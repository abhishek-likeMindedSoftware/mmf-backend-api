using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>
/// The version pattern shared by every template type (02-data-model.md section 9 and section 12):
/// publishing a Draft creates a new Published version and retires the previous one. Only Program Administrators publish.
/// </summary>
public abstract class VersionedContent : BaseEntity
{
    public PublishStatus Status { get; set; } = PublishStatus.Draft;

    /// <summary>1, 2, 3 per key.</summary>
    public int Version { get; set; } = 1;

    public DateTime? PublishedAt { get; set; }

    public string? PublishedByUserName { get; set; }
}
