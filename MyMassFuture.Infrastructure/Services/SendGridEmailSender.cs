using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Shared.DTOs;
using SendGrid;
using SendGrid.Helpers.Mail;

namespace MyMassFuture.Infrastructure.Services;

/// <summary>Sends through SendGrid (the <c>SendGrid</c> configuration section).</summary>
public sealed class SendGridEmailSender : INotificationSender
{
    public const string HttpClientName = "sendgrid";

    private const string MessageIdHeader = "X-Message-Id";

    private readonly IHttpClientFactory _clients;
    private readonly IOptions<SendGridSettings> _options;
    private readonly ILogger<SendGridEmailSender> _logger;

    public SendGridEmailSender(IHttpClientFactory clients, IOptions<SendGridSettings> options, ILogger<SendGridEmailSender> logger)
    {
        _clients = clients;
        _options = options;
        _logger = logger;
    }

    public async Task<EmailSendResult> SendEmailAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var settings = _options.Value;
        var client = new SendGridClient(_clients.CreateClient(HttpClientName), settings.ApiKey);
        var mail = MailHelper.CreateSingleEmail(
            new EmailAddress(settings.SenderEmail, settings.SenderName), new EmailAddress(message.To), message.Subject, null, message.HtmlBody);

        // Click tracking rewrites links through SendGrid, which would pass single-use tokens through its redirect.
        mail.SetClickTracking(false, false);

        var response = await client.SendEmailAsync(mail, cancellationToken);
        if (response.IsSuccessStatusCode)
        {
            var id = response.Headers.TryGetValues(MessageIdHeader, out var values) ? values.FirstOrDefault() : null;
            return EmailSendResult.Success(id);
        }

        var detail = await response.Body.ReadAsStringAsync(cancellationToken);
        _logger.LogError("SendGrid refused email \"{Subject}\" with status {StatusCode}: {Detail}", message.Subject, (int)response.StatusCode, detail);
        return EmailSendResult.Failure($"SendGrid {(int)response.StatusCode}: {detail}");
    }
}
