using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services;

/// <inheritdoc cref="IStudentEmails"/>
public sealed class StudentEmails : IStudentEmails
{
    private readonly IClaimRepository _students;
    private readonly IRecordsRepository _records;
    private readonly IEmailComposer _composer;
    private readonly INotificationSender _sender;
    private readonly AppLinkSettings _links;
    private readonly ILogger<StudentEmails> _logger;

    public StudentEmails(
        IClaimRepository students, IRecordsRepository records, IEmailComposer composer, INotificationSender sender,
        IOptions<AppLinkSettings> links, ILogger<StudentEmails> logger)
    {
        _students = students;
        _records = records;
        _composer = composer;
        _sender = sender;
        _links = links.Value;
        _logger = logger;
    }

    public async Task SendAsync(Func<CancellationToken, Task<EmailMessage>> compose, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(compose);
        try
        {
            await _sender.SendEmailAsync(await compose(cancellationToken), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "An email could not be composed or sent.");
        }
    }

    public async Task NotifyAsync(Guid studentId, NotificationType type, string templateCode, string portalPath, CancellationToken cancellationToken)
    {
        var preferences = await _records.GetNotificationPreferencesAsync(studentId, cancellationToken);
        if (!preferences.Any(p => p.Type == type && p.Email)) return;

        var student = await _students.FindStudentAsync(studentId, cancellationToken);
        if (student?.Email is not { Length: > 0 } email) return;

        await SendAsync(async ct =>
        {
            var fields = new Dictionary<string, string>
            {
                [EmailMergeFields.PreferredName] = student.PreferredName ?? student.FirstName,
                [EmailMergeFields.PortalLink] = $"{_links.PortalUrl.TrimEnd('/')}{portalPath}",
            };
            var message = await _composer.ComposeAsync(templateCode, student.PreferredLanguage, email, fields, ct);
            return message with { StudentId = studentId };
        }, cancellationToken);
    }
}
