using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Services;
using MyMassFuture.Application.Services.Reference;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Models;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.DTOs.Reference;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>
/// Deadline reminders (stories DA-141): a Program Administrator sends the reminder that is due; students who have not claimed
/// get one portal notice per reminder day, and the switch in Program Settings turns the reminders off.
/// </summary>
public sealed class DeadlineReminderServiceTests : IDisposable
{
    /// <summary>14 days before the seeded FA2027 claim deadline (May 1, 2027, Eastern Time): a reminder day in the default schedule.</summary>
    private static readonly DateTime FourteenDaysBefore = new(2027, 4, 17, 16, 0, 0, DateTimeKind.Utc);

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Only_administrators_see_or_send_reminders()
    {
        await _host.SeedAsync();

        (await Reminders(await _host.LuisAsync(), s => s.GetStatusAsync(default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await Reminders(await _host.LuisAsync(), s => s.SendDueAsync(default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await Reminders(await _host.ErinAsync(), s => s.GetStatusAsync(default))).Success.Should().BeTrue();
    }

    [Fact]
    public async Task On_a_day_that_is_not_a_reminder_day_nothing_is_sent()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();

        var status = (await Reminders(erin, s => s.GetStatusAsync(default))).Data!;
        status.Enabled.Should().BeTrue();
        status.ReminderDays.Should().Equal(30, 14, 3, 0);
        status.DueToday.Should().BeFalse();
        status.OpensAt.Should().NotBeNull();
        status.DeadlineAt.Should().NotBeNull();

        var run = await Reminders(erin, s => s.SendDueAsync(default));
        run.Success.Should().BeTrue(run.Message);
        run.Data!.Sent.Should().Be(0);
        (await _host.Query(db => db.Notifications.CountAsync(n => n.Type == NotificationType.Deadline))).Should().Be(0);
    }

    [Fact]
    public async Task On_a_reminder_day_every_student_who_has_not_claimed_gets_one_notice_and_a_second_run_sends_none()
    {
        await _host.SeedAsync();
        _host.Db.Clock.UtcNow = FourteenDaysBefore;
        var erin = await _host.ErinAsync();

        var status = (await Reminders(erin, s => s.GetStatusAsync(default))).Data!;
        status.DueToday.Should().BeTrue();
        status.DaysLeft.Should().Be(14);
        status.PendingCount.Should().BeGreaterThan(0);

        var first = await Reminders(erin, s => s.SendDueAsync(default));
        first.Success.Should().BeTrue(first.Message);
        first.Data!.Sent.Should().Be(status.PendingCount);
        first.Data.Remaining.Should().Be(0);
        var notices = await _host.Query(db => db.Notifications.Where(n => n.Type == NotificationType.Deadline).ToListAsync());
        notices.Should().HaveCount(status.PendingCount).And.OnlyContain(n => n.Channel == NotificationChannel.InApp && n.ScheduledFor != null);
        notices.Select(n => n.StudentId).Should().OnlyHaveUniqueItems();

        var second = await Reminders(erin, s => s.SendDueAsync(default));
        second.Success.Should().BeTrue(second.Message);
        second.Data!.Sent.Should().Be(0);
        (await _host.Query(db => db.Notifications.CountAsync(n => n.Type == NotificationType.Deadline))).Should().Be(status.PendingCount);
        (await Reminders(erin, s => s.GetStatusAsync(default))).Data!.LastSentAt.Should().NotBeNull();
    }

    [Fact]
    public async Task With_reminders_turned_off_nothing_is_sent_and_the_reason_is_clear()
    {
        await _host.SeedAsync();
        _host.Db.Clock.UtcNow = FourteenDaysBefore;
        await _host.Query(async db =>
        {
            (await db.ProgramSettings.SingleAsync()).RemindersEnabled = false;
            return await db.SaveChangesAsync();
        });

        var run = await Reminders(await _host.ErinAsync(), s => s.SendDueAsync(default));

        run.Success.Should().BeFalse();
        run.ErrorCode.Should().Be(ErrorCodes.RemindersDisabled);
        (await Reminders(await _host.ErinAsync(), s => s.GetStatusAsync(default))).Data!.DueToday.Should().BeFalse();
    }

    [Fact]
    public async Task After_the_claim_deadline_there_is_nothing_to_remind()
    {
        await _host.SeedAsync();
        _host.Db.Clock.UtcNow = new DateTime(2027, 5, 3, 16, 0, 0, DateTimeKind.Utc);

        var run = await Reminders(await _host.ErinAsync(), s => s.SendDueAsync(default));

        run.Success.Should().BeFalse();
        run.ErrorCode.Should().Be("CLAIM_WINDOW_CLOSED");
    }

    [Fact]
    public void Reminder_days_are_read_largest_first_without_repeats_and_fall_back_to_the_default()
    {
        ReminderSchedule.Parse("0, 14,30,14,x,-2").Should().Equal(30, 14, 0);
        ReminderSchedule.Parse(null).Should().Equal(30, 14, 3, 0);
        ReminderSchedule.Parse(" , ").Should().Equal(30, 14, 3, 0);
    }

    private async Task<T> Reminders<T>(FakeCurrentUser user, Func<DeadlineReminderService, Task<T>> act)
    {
        _host.Db.CurrentUser = user;
        await using var context = _host.Db.NewContext();
        var links = Options.Create(new AppLinkSettings { PortalUrl = ClaimServices.PortalUrl, ConsoleUrl = "https://console.example.test" });
        var service = new DeadlineReminderService(
            new ReminderRepository(context), new ClaimRepository(context), ClaimServices.Emails(context),
            new EmailComposer(new ContentRepository(context)), links, new UnitOfWork(context), user, _host.Db.Clock,
            NullLogger<DeadlineReminderService>.Instance);
        return await act(service);
    }
}
