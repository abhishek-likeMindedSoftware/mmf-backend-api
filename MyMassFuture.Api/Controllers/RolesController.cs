using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Users;

namespace MyMassFuture.Api.Controllers;

/// <summary>Security > Roles and the Users page's role picker (DHE_CONSOLE_PLAN.md section 8.3). Program and Super Administrators.</summary>
[Route("api/console/roles")]
[Authorize(Policy = PolicyConstants.ProgramAdministrator)]
public sealed class RolesController : ApiControllerBase
{
    private readonly IRoleService _roles;

    public RolesController(IRoleService roles)
    {
        _roles = roles;
    }

    [HttpGet]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<RoleDto>>>> List(CancellationToken cancellationToken) =>
        FromResult(await _roles.GetRolesAsync(cancellationToken));
}
