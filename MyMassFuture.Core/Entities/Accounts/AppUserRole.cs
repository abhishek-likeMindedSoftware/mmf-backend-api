namespace MyMassFuture.Core.Entities;

/// <summary>A role granted to a user. Unique on (User, Role).</summary>
public class AppUserRole : BaseEntity
{
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;

    public Guid RoleId { get; set; }
    public AppRole Role { get; set; } = null!;
}
