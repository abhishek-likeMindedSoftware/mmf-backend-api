using MyMassFuture.Core.Auditing;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>
/// One row for every message the app tried to send, in every environment: who it went to, what it said and whether the
/// provider accepted it. <see cref="BaseEntity.CreatedById"/> is who caused it. Single-use tokens in the body and link are
/// stored as <c>hidden</c>, because tokens are stored only as hashes.
/// </summary>
[NotAudited]
public class NotificationLog : BaseEntity
{
    public NotificationChannel Channel { get; set; }

    /// <summary>The email address it went to.</summary>
    public string To { get; set; } = string.Empty;

    /// <summary>The account with that address, when there is one.</summary>
    public Guid? RecipientUserId { get; set; }
    public string? RecipientName { get; set; }

    /// <summary>The student it is about, when there is one.</summary>
    public Guid? StudentId { get; set; }
    public Student? Student { get; set; }

    public string Subject { get; set; } = string.Empty;

    /// <summary>The HTML as sent, with tokens hidden.</summary>
    public string Body { get; set; } = string.Empty;

    /// <summary>The first link in the body, with its token hidden.</summary>
    public string? LinkUrl { get; set; }

    public string? TemplateCode { get; set; }

    /// <summary>Pickup or SendGrid.</summary>
    public string Provider { get; set; } = string.Empty;

    public NotificationLogStatus Status { get; set; }
    public string? ErrorMessage { get; set; }
    public string? ProviderMessageId { get; set; }

    /// <summary>UTC. When the send was attempted.</summary>
    public DateTime SentAt { get; set; }
}
