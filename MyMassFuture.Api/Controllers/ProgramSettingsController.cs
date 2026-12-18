using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Reference;

namespace MyMassFuture.Api.Controllers;

/// <summary>Configuration > Program Settings (DHE_CONSOLE_PLAN.md section 8.3). Program and Super Administrators read and change.</summary>
[Route("api/console/settings")]
[Authorize(Policy = PolicyConstants.ProgramAdministrator)]
public sealed class ProgramSettingsController : ApiControllerBase
{
    private readonly IProgramSettingsService _settings;
    private readonly IDeadlineReminderService _reminders;

    public ProgramSettingsController(IProgramSettingsService settings, IDeadlineReminderService reminders)
    {
        _settings = settings;
        _reminders = reminders;
    }

    [HttpGet]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ProgramSettingsDto>>> Get(CancellationToken cancellationToken) =>
        FromResult(await _settings.GetAsync(cancellationToken));

    [HttpPut]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ProgramSettingsDto>>> Update([FromBody] UpdateSettingsRequest request, CancellationToken cancellationToken) =>
        FromResult(await _settings.UpdateAsync(request, cancellationToken));

    /// <summary>Where the deadline reminders stand today: the schedule, the deadline and who is waiting for a reminder.</summary>
    [HttpGet("reminders")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ReminderStatusDto>>> ReminderStatus(CancellationToken cancellationToken) =>
        FromResult(await _reminders.GetStatusAsync(cancellationToken));

    /// <summary>Sends today's deadline reminder to the students who have not claimed and do not have it yet.</summary>
    [HttpPost("reminders/send")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ReminderRunDto>>> SendReminders(CancellationToken cancellationToken) =>
        FromResult(await _reminders.SendDueAsync(cancellationToken));
}
