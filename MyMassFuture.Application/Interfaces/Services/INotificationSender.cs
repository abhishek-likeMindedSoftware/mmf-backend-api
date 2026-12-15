namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Sends a rendered message on a channel. The implementation is chosen by configuration (<c>Email:Provider</c>);
/// B12 adds SendGrid, Twilio and the captured console outbox.
/// </summary>
public interface INotificationSender
{
    Task SendEmailAsync(EmailMessage message, CancellationToken cancellationToken);
}

/// <summary>A rendered email to one address.</summary>
public sealed record EmailMessage(string To, string Subject, string HtmlBody);
