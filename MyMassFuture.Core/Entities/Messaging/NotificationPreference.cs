using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>A student's channels for one notification type. Unique on (Student, Type).</summary>
public class NotificationPreference : BaseEntity
{
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public NotificationType Type { get; set; }

    /// <summary>The service rejects false for Deadline.</summary>
    public bool InApp { get; set; } = true;

    public bool Email { get; set; }
    public bool Sms { get; set; }
}
