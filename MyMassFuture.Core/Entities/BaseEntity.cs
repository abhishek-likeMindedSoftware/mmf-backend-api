namespace MyMassFuture.Core.Entities;

/// <summary>
/// Every entity inherits this (Documents/docs/mymassfuture/02-data-model.md). The audit fields are stamped by
/// <c>MyMassFutureDbContext.SaveChanges</c> from <c>ICurrentUser</c> and <c>IClock</c>; services never set them.
/// </summary>
/// <remarks>
/// The user columns hold <c>AppUser.Id</c> (as axcces-manager <c>CreatedById</c>), not a name or email, so they stay
/// correct when a user's email changes. They have no navigation property and no foreign key constraint: users are
/// deactivated, never deleted. The readable who-did-what record is <c>AuditLog</c>.
/// Nothing is hard deleted: removing an entity sets <see cref="IsDeleted"/>, <see cref="DeletedAt"/> and
/// <see cref="DeletedById"/> in <c>SaveChanges</c>, a global query filter hides the row, and unique indexes apply
/// to rows that are not deleted only.
/// </remarks>
public abstract class BaseEntity
{
    public Guid Id { get; set; }

    /// <summary>UTC.</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>The <c>AppUser.Id</c> that created the row; null when the system did (jobs, seed, imports).</summary>
    public Guid? CreatedById { get; set; }

    /// <summary>UTC.</summary>
    public DateTime? UpdatedAt { get; set; }

    /// <summary>The <c>AppUser.Id</c> that last changed the row; null when the system did.</summary>
    public Guid? UpdatedById { get; set; }

    /// <summary>Soft delete: true once the row was removed. Set by <c>SaveChanges</c>; services call Remove.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>UTC. When the row was removed.</summary>
    public DateTime? DeletedAt { get; set; }

    /// <summary>The <c>AppUser.Id</c> that removed the row; null when the system did.</summary>
    public Guid? DeletedById { get; set; }
}
