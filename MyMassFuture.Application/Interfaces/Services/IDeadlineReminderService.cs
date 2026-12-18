using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Reference;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Deadline reminders for students who have not claimed a spot (STUDENT_GUARDIAN_PORTAL_PLAN.md, Notifications). There is no background
/// worker yet, so a Program Administrator sends the reminders that are due from Program Settings.
/// </summary>
public interface IDeadlineReminderService
{
    /// <summary>Where the reminders stand today. Program and Super Administrators only.</summary>
    Task<ServiceResult<ReminderStatusDto>> GetStatusAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Sends today's reminder to every student who has not claimed and has not had it yet: a portal notification for each, and an
    /// email unless the student turned deadline emails off. Safe to run again: nobody gets the same day's reminder twice.
    /// </summary>
    Task<ServiceResult<ReminderRunDto>> SendDueAsync(CancellationToken cancellationToken);
}
