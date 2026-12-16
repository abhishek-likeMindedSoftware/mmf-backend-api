using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Reference;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Program Settings (DHE_CONSOLE_PLAN.md section 8.3, GET and PUT /console/settings): the single settings row that the
/// claim, linking, guardian, delivery and upload rules read (02-data-model.md ProgramSetting, 03-business-rules.md).
/// Program and Super Administrators read and change it, with a reason.
/// </summary>
public interface IProgramSettingsService
{
    /// <summary>The settings, or the defaults from 02-data-model.md when the row was never saved.</summary>
    Task<ServiceResult<ProgramSettingsDto>> GetAsync(CancellationToken cancellationToken);

    /// <summary>Checks and saves every setting in one save, audited with the reason. Creates the row when there is none.</summary>
    Task<ServiceResult<ProgramSettingsDto>> UpdateAsync(UpdateSettingsRequest request, CancellationToken cancellationToken);
}
