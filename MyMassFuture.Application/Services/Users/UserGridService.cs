using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Users;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Users;

namespace MyMassFuture.Application.Services.Users;

/// <inheritdoc cref="IUserGridService"/>
public sealed class UserGridService : IUserGridService
{
    public const string GridName = "users";

    /// <summary>
    /// The Users grid: every registered account, portal and console. <c>roles</c> is a list field: a role filter matches anyone holding that role. <c>q</c> searches
    /// name, username, email and role keys. Opens sorted by name.
    /// </summary>
    public static readonly GridDefinition<ConsoleUserGridSource, ConsoleUserDto> Grid =
        new GridDefinition<ConsoleUserGridSource, ConsoleUserDto>(GridName, u => u.Id, ToRow)
            .Field("displayName", "Name", u => u.DisplayName)
            .Field("userName", "Username", u => u.UserName)
            .Field("email", "Email", u => u.Email)
            .Field("phoneNumber", "Phone", u => u.PhoneNumber)
            .ListField("roles", "Roles", u => u.Roles, RoleConstants.DisplayName)
            .Field("institution.code", "College code", u => u.InstitutionCode)
            .Field("institution.shortName", "College", u => u.InstitutionShortName)
            .Field("isActive", "Active", u => u.IsActive)
            .Field("mustChangePassword", "Must set a password", u => u.MustChangePassword)
            .Field("lastSignInAt", "Last sign-in", u => u.LastSignInAt)
            .Search(u => u.DisplayName, u => u.UserName, u => u.Email)
            .SearchList(u => u.Roles)
            .SortBy("displayName");

    private readonly IAccountRepository _accounts;
    private readonly IGridService _grid;
    private readonly ICurrentUser _currentUser;

    public UserGridService(IAccountRepository accounts, IGridService grid, ICurrentUser currentUser)
    {
        _accounts = accounts;
        _grid = grid;
        _currentUser = currentUser;
    }

    public Task<ServiceResult<GridResult<ConsoleUserDto>>> GetPageAsync(GridQuery query, CancellationToken cancellationToken) =>
        IsAdministrator()
            ? _grid.PageAsync(Grid, _accounts.UserGridRows(), query, cancellationToken)
            : Task.FromResult(ServiceResult<GridResult<ConsoleUserDto>>.Forbidden());

    public Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync(GridValuesQuery query, CancellationToken cancellationToken) =>
        IsAdministrator()
            ? _grid.ValuesAsync(Grid, _accounts.UserGridRows(), query, cancellationToken)
            : Task.FromResult(ServiceResult<IReadOnlyList<ColumnValueDto>>.Forbidden());

    public Task<ServiceResult<GridFile>> ExportAsync(GridExportQuery query, CancellationToken cancellationToken) =>
        IsAdministrator()
            ? _grid.ExportAsync(Grid, _accounts.UserGridRows(), query, cancellationToken)
            : Task.FromResult(ServiceResult<GridFile>.Forbidden());

    /// <summary>A grid row as the API sends it; also the shape <see cref="UserService"/> returns.</summary>
    internal static ConsoleUserDto ToRow(ConsoleUserGridSource u) => new(
        u.Id,
        u.UserName,
        u.Email,
        u.FirstName,
        u.LastName,
        u.DisplayName,
        u.PhoneNumber,
        u.Roles.Order(StringComparer.Ordinal).Select(r => new RoleRef(r, RoleConstants.DisplayName(r))).ToList(),
        u.InstitutionCode is { } code && u.InstitutionSegment is { } segment
            ? new InstitutionRef(code, u.InstitutionShortName ?? code, u.InstitutionSlug ?? string.Empty, segment)
            : null,
        u.IsActive,
        u.MustChangePassword,
        u.LastSignInAt);

    /// <summary>Users and roles are managed by Program and Super Administrators (the ProgramAdministrator policy).</summary>
    private bool IsAdministrator() => RoleConstants.AdministratorRoles.Any(_currentUser.IsInRole);
}
