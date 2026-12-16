using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Services;

/// <summary>
/// Development and Demo only: sends through the configured sender, then keeps a copy as an <see cref="OutboxMessage"/> so the
/// console Outbox shows what went out. The copy is saved in its own scope, so it does not depend on the caller saving, and the
/// token of any single-use link (<c>?token=</c>) is hidden: tokens are stored only as hashes. The pickup .eml file keeps the
/// working link for developers.
/// </summary>
public sealed partial class OutboxCapturingSender : INotificationSender
{
    /// <summary>What a hidden token reads as in the stored copy.</summary>
    public const string HiddenToken = "hidden";

    private readonly INotificationSender _inner;
    private readonly IServiceScopeFactory _scopes;
    private readonly IClock _clock;
    private readonly ILogger<OutboxCapturingSender> _logger;

    public OutboxCapturingSender(INotificationSender inner, IServiceScopeFactory scopes, IClock clock, ILogger<OutboxCapturingSender> logger)
    {
        _inner = inner;
        _scopes = scopes;
        _clock = clock;
        _logger = logger;
    }

    public async Task<EmailSendResult> SendEmailAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var result = await _inner.SendEmailAsync(message, cancellationToken);
        if (!result.Sent) return result;

        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MyMassFutureDbContext>();
        db.OutboxMessages.Add(new OutboxMessage
        {
            Channel = NotificationChannel.Email,
            To = message.To,
            Subject = message.Subject,
            Body = HideTokens(message.HtmlBody),
            TemplateCode = message.TemplateCode,
            StudentId = message.StudentId,
            SentAt = _clock.UtcNow,
        });
        await db.SaveChangesAsync(cancellationToken);

        // The subject only: the body holds links.
        _logger.LogInformation("Email \"{Subject}\" kept in the demo outbox", message.Subject);
        return result;
    }

    /// <summary>Replaces the value of every <c>token=</c> query parameter and family link with <see cref="HiddenToken"/>.</summary>
    public static string HideTokens(string body) => TokenParameter().Replace(body, $"$1{HiddenToken}");

    [GeneratedRegex(@"([?&](?:amp;)?token=|/family/open/)[^&?#/""'\s<>]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TokenParameter();
}
