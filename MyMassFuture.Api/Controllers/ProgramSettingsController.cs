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

    public ProgramSettingsController(IProgramSettingsService settings)
    {
        _settings = settings;
    }

    [HttpGet]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ProgramSettingsDto>>> Get(CancellationToken cancellationToken) =>
        FromResult(await _settings.GetAsync(cancellationToken));

    [HttpPut]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ProgramSettingsDto>>> Update([FromBody] UpdateSettingsRequest request, CancellationToken cancellationToken) =>
        FromResult(await _settings.UpdateAsync(request, cancellationToken));
}
