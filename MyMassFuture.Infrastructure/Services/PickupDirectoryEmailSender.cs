using System.Net.Mail;
using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Shared.DTOs;

namespace MyMassFuture.Infrastructure.Services;

/// <summary>
/// Writes each email as an .eml file to <c>Email:PickupDirectory</c> instead of sending it (Development and Demo),
/// so a developer opens the verification or reset link from the file. Nothing leaves the machine.
/// </summary>
public sealed class PickupDirectoryEmailSender : INotificationSender
{
    private readonly EmailSettings _settings;
    private readonly string _directory;
    private readonly ILogger<PickupDirectoryEmailSender> _logger;

    public PickupDirectoryEmailSender(IOptions<EmailSettings> options, IHostEnvironment environment, ILogger<PickupDirectoryEmailSender> logger)
    {
        _settings = options.Value;
        _logger = logger;

        if (string.IsNullOrWhiteSpace(_settings.PickupDirectory))
        {
            throw new InvalidOperationException("Email:PickupDirectory is required for the Pickup email provider.");
        }

        _directory = Path.GetFullPath(_settings.PickupDirectory, environment.ContentRootPath);
    }

    public async Task<EmailSendResult> SendEmailAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        Directory.CreateDirectory(_directory);

        using var mail = new MailMessage
        {
            From = new MailAddress(_settings.FromAddress, _settings.FromName),
            Subject = message.Subject,
            Body = message.HtmlBody,
            IsBodyHtml = true,
            BodyEncoding = Encoding.UTF8,
            SubjectEncoding = Encoding.UTF8,
        };
        mail.To.Add(message.To);

        using var client = new SmtpClient
        {
            DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory,
            PickupDirectoryLocation = _directory,
        };
        await client.SendMailAsync(mail, cancellationToken);

        // The subject only: the body holds single-use links.
        _logger.LogInformation("Email \"{Subject}\" written to the pickup directory {PickupDirectory}", message.Subject, _directory);
        return EmailSendResult.Success();
    }
}
