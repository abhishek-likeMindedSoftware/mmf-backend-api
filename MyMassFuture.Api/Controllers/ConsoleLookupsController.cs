using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Console;

namespace MyMassFuture.Api.Controllers;

/// <summary>Console pick lists and the student picker.</summary>
[Route("api/console")]
[Authorize(Policy = PolicyConstants.ConsoleUser)]
public sealed class ConsoleLookupsController : ApiControllerBase
{
    private readonly IConsoleLookupService _lookups;

    public ConsoleLookupsController(IConsoleLookupService lookups)
    {
        _lookups = lookups;
    }

    /// <summary>Colleges (institution users: their own), terms and choice lists.</summary>
    [HttpGet("lookups")]
    [Authorize(Policy = PolicyConstants.ConsoleUser)]
    public async Task<ActionResult<ApiResponse<ConsoleLookupsDto>>> Lookups(CancellationToken cancellationToken) =>
        FromResult(await _lookups.GetLookupsAsync(cancellationToken));

    /// <summary>Up to 10 students by name or SASID ending, for pickers such as "Preview as".</summary>
    [HttpGet("students/lookup")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<StudentRef>>>> Students([FromQuery] string? q, CancellationToken cancellationToken) =>
        FromResult(await _lookups.SearchStudentsAsync(q, cancellationToken));
}
