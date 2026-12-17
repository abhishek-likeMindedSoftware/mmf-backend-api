using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Users;

namespace MyMassFuture.Api.Controllers;

/// <summary>
/// Console accounts: the Users grid, and add, edit and reset password (DHE_CONSOLE_PLAN.md sections 8.1 and 8.3).
/// Program and Super Administrators.
/// </summary>
[Route("api/console/users")]
[Authorize(Policy = PolicyConstants.ProgramAdministrator)]
public sealed class UsersController : ApiControllerBase
{
    private readonly IUserGridService _users;
    private readonly IUserService _userService;

    public UsersController(IUserGridService users, IUserService userService)
    {
        _users = users;
        _userService = userService;
    }

    [HttpGet]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<GridResult<ConsoleUserDto>>>> List([FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _users.GetPageAsync(query, cancellationToken));

    /// <summary>The distinct values of one column, for its filter checklist (roles count each role a user holds).</summary>
    [HttpGet("values")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> Values([FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _users.GetValuesAsync(query, cancellationToken));

    /// <summary>Every matching user as CSV or XLSX (at most 50,000 rows; audited).</summary>
    [HttpGet("export")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> Export([FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _users.ExportAsync(query, cancellationToken));

    [HttpGet("{id:guid}")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ConsoleUserDto>>> Get(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _userService.GetAsync(id, cancellationToken));

    /// <summary>A new console account with the first password the administrator chooses.</summary>
    [HttpPost]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ConsoleUserDto>>> Create(CreateUserRequest request, CancellationToken cancellationToken) =>
        FromResult(await _userService.CreateAsync(request, cancellationToken), HttpStatusCode.Created);

    /// <summary>Names, phone, roles, college and active, and the email for a Super Administrator. The username and password do not change here.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ConsoleUserDto>>> Update(Guid id, UpdateUserRequest request, CancellationToken cancellationToken) =>
        FromResult(await _userService.UpdateAsync(id, request, cancellationToken));

    /// <summary>A one-time temporary password the user must change at next sign-in.</summary>
    [HttpPost("{id:guid}/reset-password")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<TemporaryPasswordDto>>> ResetPassword(Guid id, ReasonRequest request, CancellationToken cancellationToken) =>
        FromResult(await _userService.ResetPasswordAsync(id, request, cancellationToken));
}
