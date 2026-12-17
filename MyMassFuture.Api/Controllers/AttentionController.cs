using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Console;

namespace MyMassFuture.Api.Controllers;

/// <summary>What waits on the console caller: the side menu badges and the notification bell (DHE_CONSOLE_PLAN.md section 8.3). Every console role.</summary>
[Route("api/console/attention")]
[Authorize(Policy = PolicyConstants.ConsoleUser)]
public sealed class AttentionController : ApiControllerBase
{
    private readonly IAttentionService _attention;

    public AttentionController(IAttentionService attention)
    {
        _attention = attention;
    }

    /// <summary>The things with a count above zero for this caller; institution users get their own college's.</summary>
    [HttpGet]
    [Authorize(Policy = PolicyConstants.ConsoleUser)]
    public async Task<ActionResult<ApiResponse<AttentionDto>>> Get(CancellationToken cancellationToken) =>
        FromResult(await _attention.GetAsync(cancellationToken));
}
