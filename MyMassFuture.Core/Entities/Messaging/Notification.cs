using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>A message to a student or a guardian on one channel. Exactly one of Student or Guardian is set.</summary>
public class Notification : BaseEntity
{
    public Guid? StudentId { get; set; }
    public Student? Student { get; set; }

    public Guid? GuardianId { get; set; }
    public Guardian? Guardian { get; set; }

    public NotificationType Type { get; set; }
    public NotificationChannel Channel { get; set; }
    public string Title { get; set; } = string.Empty;

    /// <summary>Rendered from a template.</summary>
    public string Body { get; set; } = string.Empty;

    /// <summary>A portal route.</summary>
    public string? LinkUrl { get; set; }

    public NotificationStatus Status { get; set; } = NotificationStatus.Queued;

    /// <summary>For deadline reminders.</summary>
    public DateTime? ScheduledFor { get; set; }

    public DateTime? SentAt { get; set; }
    public DateTime? ReadAt { get; set; }

    public Guid? EmailTemplateId { get; set; }
    public EmailTemplate? EmailTemplate { get; set; }
}
