using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Tests.Auth;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Infrastructure.Services;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

public sealed class NotificationLogTests : IDisposable
{
    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task A_sent_email_is_logged_with_its_body_and_link_and_the_token_hidden()
    {
        await _host.SeedAsync();
        var inner = new RecordingEmailSender();

        var result = await SendAsync(inner, "<p><a href=\"https://portal.test/verify-email?token=abc123\">Confirm</a></p>");

        result.Sent.Should().BeTrue();
        var row = await _host.Query(db => db.NotificationLogs.SingleAsync());
        row.Status.Should().Be(NotificationLogStatus.Sent);
        row.LinkUrl.Should().Be("https://portal.test/verify-email?token=hidden");
        row.Body.Should().NotContain("abc123");
        row.Provider.Should().Be("Pickup");
    }

    [Fact]
    public async Task A_refused_email_is_logged_as_failed_with_the_reason()
    {
        await _host.SeedAsync();
        var inner = new RecordingEmailSender { Fails = true };

        var result = await SendAsync(inner, "<p>Hi</p>");

        result.Sent.Should().BeFalse();
        var row = await _host.Query(db => db.NotificationLogs.SingleAsync());
        row.Status.Should().Be(NotificationLogStatus.Failed);
        row.ErrorMessage.Should().Be("Refused.");
    }

    private async Task<EmailSendResult> SendAsync(INotificationSender inner, string body)
    {
        using var services = new ServiceCollection()
            .AddScoped<MyMassFutureDbContext>(_ => _host.Db.NewContext())
            .BuildServiceProvider();
        var sender = new LoggingEmailSender(
            inner, "Pickup", services.GetRequiredService<IServiceScopeFactory>(), _host.Db.Clock, NullLogger<LoggingEmailSender>.Instance);
        return await sender.SendEmailAsync(new EmailMessage("someone@example.org", "Hello", body), default);
    }
}
