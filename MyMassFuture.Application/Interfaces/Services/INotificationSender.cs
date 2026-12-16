namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Sends a rendered message. The provider is chosen by configuration (<c>Email:Provider</c>: <c>Pickup</c> or <c>SendGrid</c>).
/// Every send, successful or not, is recorded in <c>NotificationLog</c>.
/// </summary>
public interface INotificationSender
{
    /// <summary>Sends one email. A provider failure is returned in the result, not thrown.</summary>
    Task<EmailSendResult> SendEmailAsync(EmailMessage message, CancellationToken cancellationToken);
}

/// <summary>
/// A rendered email to one address. <paramref name="TemplateCode"/> is the email template it came from and
/// <paramref name="StudentId"/> the student it is about, when there is one; the send log and the demo outbox show both.
/// </summary>
public sealed record EmailMessage(string To, string Subject, string HtmlBody, string? TemplateCode = null, Guid? StudentId = null);

/// <summary>What the provider said. <paramref name="Error"/> never holds credentials.</summary>
public sealed record EmailSendResult(bool Sent, string? ProviderMessageId = null, string? Error = null)
{
    public static EmailSendResult Success(string? providerMessageId = null) => new(true, providerMessageId);

    public static EmailSendResult Failure(string error) => new(false, Error: error);
}
