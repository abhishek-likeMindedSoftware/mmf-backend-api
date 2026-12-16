using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>
/// A copy of an email or text message the app sent, kept only in Development and Demo so the console Outbox can show it
/// (03-business-rules.md: in the demo nothing reaches real people). Single-use links in the body are stored with the token hidden.
/// </summary>
public class OutboxMessage : BaseEntity
{
    /// <summary>Email or Sms.</summary>
    public NotificationChannel Channel { get; set; }

    /// <summary>The email address or mobile number it went to.</summary>
    public string To { get; set; } = string.Empty;

    /// <summary>Emails only.</summary>
    public string? Subject { get; set; }

    /// <summary>HTML for an email, plain text for a text message.</summary>
    public string Body { get; set; } = string.Empty;

    /// <summary>The email template it was rendered from, when there is one.</summary>
    public string? TemplateCode { get; set; }

    /// <summary>The student it is about, when there is one.</summary>
    public Guid? StudentId { get; set; }
    public Student? Student { get; set; }

    public DateTime SentAt { get; set; }
}
