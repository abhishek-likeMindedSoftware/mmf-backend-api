using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Content;

namespace MyMassFuture.Api.Controllers;

/// <summary>Seed missing system content (DHE_CONSOLE_PLAN.md section 8.3, Administration): Super Administrators only.</summary>
[Route("api/console/system-content")]
[Authorize(Policy = PolicyConstants.SuperAdministrator)]
public sealed class SystemContentController : ApiControllerBase
{
    private readonly ISystemContentService _systemContent;

    public SystemContentController(ISystemContentService systemContent)
    {
        _systemContent = systemContent;
    }

    /// <summary>Adds the system content the code ships with that the database does not have yet; changes nothing that is there.</summary>
    [HttpPost("seed")]
    [Authorize(Policy = PolicyConstants.SuperAdministrator)]
    public async Task<ActionResult<ApiResponse<SeedSystemContentResultDto>>> Seed(CancellationToken cancellationToken) =>
        FromResult(await _systemContent.SeedMissingAsync(cancellationToken));
}
