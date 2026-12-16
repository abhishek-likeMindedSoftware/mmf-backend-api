using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Console;

namespace MyMassFuture.Api.Controllers;

/// <summary>The console home page (DHE_CONSOLE_PLAN.md section 8.3 "Lookups and overview"). Every console role (overview.view).</summary>
[Route("api/console/overview")]
[Authorize(Policy = PolicyConstants.ConsoleUser)]
public sealed class OverviewController : ApiControllerBase
{
    private readonly IOverviewService _overview;

    public OverviewController(IOverviewService overview)
    {
        _overview = overview;
    }

    /// <summary>The term's figures (current term when <paramref name="term"/> is empty); institution users get their own college's.</summary>
    [HttpGet]
    [Authorize(Policy = PolicyConstants.ConsoleUser)]
    public async Task<ActionResult<ApiResponse<OverviewDto>>> Get([FromQuery] string? term, CancellationToken cancellationToken) =>
        FromResult(await _overview.GetAsync(term, cancellationToken));
}
