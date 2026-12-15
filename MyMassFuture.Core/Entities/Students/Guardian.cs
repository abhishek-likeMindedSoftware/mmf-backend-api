namespace MyMassFuture.Core.Entities;

/// <summary>A parent or guardian who follows a student's plan read-only.</summary>
public class Guardian : BaseEntity
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? MobilePhone { get; set; }

    /// <summary>The guardian's account. Unique when not null.</summary>
    public Guid? UserId { get; set; }
    public AppUser? User { get; set; }
}
