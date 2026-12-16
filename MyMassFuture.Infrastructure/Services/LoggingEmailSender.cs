using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Services;

/// <summary>
/// The outermost sender: calls the provider, then writes one <see cref="NotificationLog"/> row in its own scope, so the row
/// does not depend on the caller saving.
/// </summary>
public sealed partial class LoggingEmailSender : INotificationSender
{
    private const int ToMax = 254;
    private const int NameMax = 150;
    private const int SubjectMax = 200;
    private const int LinkMax = 500;
    private const int ErrorMax = 1000;

    private readonly INotificationSender _inner;
    private readonly string _provider;
    private readonly IServiceScopeFactory _scopes;
    private readonly IClock _clock;
    private readonly ILogger<LoggingEmailSender> _logger;

    public LoggingEmailSender(
        INotificationSender inner, string provider, IServiceScopeFactory scopes, IClock clock, ILogger<LoggingEmailSender> logger)
    {
        _inner = inner;
        _provider = provider;
        _scopes = scopes;
        _clock = clock;
        _logger = logger;
    }

    public async Task<EmailSendResult> SendEmailAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        EmailSendResult result;
        try
        {
            result = await _inner.SendEmailAsync(message, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "Email \"{Subject}\" could not be sent.", message.Subject);
            result = EmailSendResult.Failure(ex.Message);
        }

        await RecordAsync(message, result);
        return result;
    }

    /// <summary>Not cancellable: an email that went out is recorded even if the request is gone.</summary>
    private async Task RecordAsync(EmailMessage message, EmailSendResult result)
    {
        try
        {
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MyMassFutureDbContext>();

            var email = message.To.Trim().ToLowerInvariant();
            var user = await db.AppUsers.AsNoTracking()
                .Where(u => u.Email == email).Select(u => new { u.Id, u.DisplayName }).FirstOrDefaultAsync();
            var studentId = message.StudentId;
            if (studentId is null && user is not null)
            {
                studentId = await db.Students.Where(s => s.UserId == user.Id).Select(s => (Guid?)s.Id).FirstOrDefaultAsync();
            }

            var body = OutboxCapturingSender.HideTokens(message.HtmlBody);
            var link = FirstLink().Match(body);
            db.NotificationLogs.Add(new NotificationLog
            {
                Channel = NotificationChannel.Email,
                To = Cut(message.To, ToMax)!,
                RecipientUserId = user?.Id,
                RecipientName = Cut(user?.DisplayName, NameMax),
                StudentId = studentId,
                Subject = Cut(message.Subject, SubjectMax)!,
                Body = body,
                LinkUrl = link.Success ? Cut(WebUtility.HtmlDecode(link.Groups[1].Value), LinkMax) : null,
                TemplateCode = message.TemplateCode,
                Provider = _provider,
                Status = result.Sent ? NotificationLogStatus.Sent : NotificationLogStatus.Failed,
                ErrorMessage = Cut(result.Error, ErrorMax),
                ProviderMessageId = Cut(result.ProviderMessageId, NameMax),
                SentAt = _clock.UtcNow,
            });
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "The send of email \"{Subject}\" could not be written to the notification log.", message.Subject);
        }
    }

    private static string? Cut(string? value, int max) => value is null || value.Length <= max ? value : value[..max];

    [GeneratedRegex("href=\"([^\"]+)\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FirstLink();
}
