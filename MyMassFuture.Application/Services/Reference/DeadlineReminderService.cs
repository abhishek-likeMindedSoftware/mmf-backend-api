using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Claims;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.DTOs.Reference;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Reference;

/// <inheritdoc cref="IDeadlineReminderService"/>
/// <remarks>
/// A reminder is kept as a portal notification whose <c>ScheduledFor</c> is the start of that Eastern day. That row is also how a
/// second run on the same day knows who already has it.
/// </remarks>
public sealed class DeadlineReminderService : IDeadlineReminderService
{
    /// <summary>The most students one run sends to, so a request stays short. Running again continues with the rest.</summary>
    public const int MaxPerRun = 500;

    private const string DateFormat = "MMMM d, yyyy";
    private const string OffersRoute = "/portal/offers";

    private readonly IReminderRepository _reminders;
    private readonly IClaimRepository _claims;
    private readonly IStudentEmails _emails;
    private readonly IEmailComposer _composer;
    private readonly AppLinkSettings _links;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly ILogger<DeadlineReminderService> _logger;

    public DeadlineReminderService(
        IReminderRepository reminders, IClaimRepository claims, IStudentEmails emails, IEmailComposer composer, IOptions<AppLinkSettings> links,
        IUnitOfWork unitOfWork, ICurrentUser currentUser, IClock clock, ILogger<DeadlineReminderService> logger)
    {
        _reminders = reminders;
        _claims = claims;
        _emails = emails;
        _composer = composer;
        _links = links.Value;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
        _logger = logger;
    }

    public async Task<ServiceResult<ReminderStatusDto>> GetStatusAsync(CancellationToken cancellationToken)
    {
        if (!ConsoleCaller.IsAdministrator(_currentUser)) return ServiceResult<ReminderStatusDto>.Forbidden();

        var settings = await _claims.GetSettingsAsync(cancellationToken);
        var term = await _claims.GetCurrentTermAsync(cancellationToken);
        var days = ReminderSchedule.Parse(settings.ReminderDaysBeforeDeadline);
        var status = new ReminderStatusDto
        {
            Enabled = settings.RemindersEnabled,
            ReminderDays = [.. days],
            TermName = term?.Name,
            OpensAt = term?.ClaimWindowOpensAt,
            DeadlineAt = term?.ClaimDeadlineAt,
            WithdrawDeadlineAt = term is null ? null : ClaimWithdrawal.DeadlineOf(term),
            LastSentAt = await _reminders.GetLastSentAtAsync(cancellationToken),
        };

        if (term is not null && ClaimRules.WindowOpen(term, _clock.UtcNow))
        {
            status.DaysLeft = DaysLeft(term);
            status.DueToday = settings.RemindersEnabled && days.Contains(status.DaysLeft.Value);
            if (status.DueToday)
            {
                status.PendingCount = await _reminders.CountPendingAsync(term.Id, ReminderDay(), cancellationToken);
            }
        }

        return ServiceResult<ReminderStatusDto>.Ok(status);
    }

    public async Task<ServiceResult<ReminderRunDto>> SendDueAsync(CancellationToken cancellationToken)
    {
        if (!ConsoleCaller.IsAdministrator(_currentUser)) return ServiceResult<ReminderRunDto>.Forbidden();

        var settings = await _claims.GetSettingsAsync(cancellationToken);
        if (!settings.RemindersEnabled)
        {
            return ServiceResult<ReminderRunDto>.Invalid(ErrorCodes.RemindersDisabled, "Deadline reminders are turned off in Program Settings.");
        }

        var term = await _claims.GetCurrentTermAsync(cancellationToken);
        if (term is null || !ClaimRules.WindowOpen(term, _clock.UtcNow))
        {
            return ServiceResult<ReminderRunDto>.Invalid(ClaimRules.ClaimWindowClosed, "The claim window is not open, so there is no deadline to remind students about.");
        }

        var daysLeft = DaysLeft(term);
        if (!ReminderSchedule.Parse(settings.ReminderDaysBeforeDeadline).Contains(daysLeft))
        {
            return ServiceResult<ReminderRunDto>.Ok(new ReminderRunDto(), "No reminder is due today.");
        }

        var day = ReminderDay();
        var batch = await _reminders.GetPendingAsync(term.Id, day, MaxPerRun, cancellationToken);
        if (batch.Count == 0)
        {
            return ServiceResult<ReminderRunDto>.Ok(new ReminderRunDto(), "Everyone who needs today's reminder already has it.");
        }

        var now = _clock.UtcNow;
        var deadline = EasternTime.FromUtc(term.ClaimDeadlineAt).ToString(DateFormat, CultureInfo.InvariantCulture);
        var when = daysLeft == 0 ? "today" : daysLeft == 1 ? "in 1 day" : $"in {daysLeft} days";
        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            foreach (var student in batch)
            {
                _reminders.AddNotification(new Notification
                {
                    StudentId = student.StudentId, Type = NotificationType.Deadline, Channel = NotificationChannel.InApp,
                    Title = $"Claim your spot by {deadline}", Body = $"The claim window closes {when}.", LinkUrl = OffersRoute,
                    Status = NotificationStatus.Sent, ScheduledFor = day, SentAt = now,
                });
            }

            await _unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);

        // The reminders are saved first, so a failed email never makes the next run send the portal notification again.
        foreach (var student in batch.Where(s => s.EmailOn))
        {
            await _emails.SendAsync(async ct =>
            {
                var fields = new Dictionary<string, string>
                {
                    [EmailMergeFields.PreferredName] = student.PreferredName ?? student.FirstName,
                    [EmailMergeFields.Deadline] = deadline,
                    [EmailMergeFields.PortalLink] = $"{_links.PortalUrl.TrimEnd('/')}{OffersRoute}",
                };
                var message = await _composer.ComposeAsync(EmailTemplateCodes.DeadlineReminder, student.PreferredLanguage, student.Email!, fields, ct);
                return message with { StudentId = student.StudentId };
            }, cancellationToken);
        }

        var remaining = await _reminders.CountPendingAsync(term.Id, day, cancellationToken);
        _logger.LogInformation("Deadline reminders sent: {Sent} students, {Remaining} still waiting, {DaysLeft} days left.", batch.Count, remaining, daysLeft);
        return ServiceResult<ReminderRunDto>.Ok(new ReminderRunDto { Sent = batch.Count, Remaining = remaining }, $"Sent the reminder to {batch.Count} students.");
    }

    /// <summary>Whole days from today to the deadline day, both Eastern Time dates.</summary>
    private int DaysLeft(Term term) => EasternTime.DateOf(term.ClaimDeadlineAt).DayNumber - _clock.EasternToday.DayNumber;

    /// <summary>The start of today in Eastern Time, in UTC: the key of one day's reminder.</summary>
    private DateTime ReminderDay() => EasternTime.StartOfDayUtc(_clock.EasternToday);
}
