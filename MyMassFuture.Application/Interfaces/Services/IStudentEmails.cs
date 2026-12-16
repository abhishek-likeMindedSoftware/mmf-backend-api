using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Emails that follow a saved change. Call after saving. Neither method throws for a missing template or a failed send:
/// the change already happened, so the problem is logged.
/// </summary>
public interface IStudentEmails
{
    /// <summary>A transactional email (an invite, a consent request, a claim confirmation): always sent.</summary>
    Task SendAsync(Func<CancellationToken, Task<EmailMessage>> compose, CancellationToken cancellationToken);

    /// <summary>
    /// An update to a student, sent only when they turned on email for <paramref name="type"/>.
    /// <paramref name="portalPath"/> is the portal route the email links to.
    /// </summary>
    Task NotifyAsync(Guid studentId, NotificationType type, string templateCode, string portalPath, CancellationToken cancellationToken);
}
