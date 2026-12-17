using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Auth;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Users;

namespace MyMassFuture.Application.Services.Users;

/// <inheritdoc cref="IUserService"/>
public sealed class UserService : IUserService
{
    public const string PasswordResetAction = "User.PasswordReset";

    // Temporary passwords: no look-alike characters (0/O, 1/l/I), so they can be read out and typed.
    private const string TemporaryLetters = "ABCDEFGHJKMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz";
    private const string TemporaryDigits = "23456789";
    private const string TemporaryPrefix = "Temp-";
    private const int TemporaryLetterCount = 6;
    private const int TemporaryDigitCount = 4;

    private static readonly HashSet<string> NoRoles = [];

    private const string ReasonMessage = "Enter a reason.";
    private const string WeakPasswordMessage = "Use at least 10 characters with a letter and a number, not the email or username.";

    private readonly IAccountRepository _accounts;
    private readonly IReferenceRepository _reference;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasher<AppUser> _passwordHasher;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly ILogger<UserService> _logger;

    public UserService(
        IAccountRepository accounts,
        IReferenceRepository reference,
        IUnitOfWork unitOfWork,
        IPasswordHasher<AppUser> passwordHasher,
        IClock clock,
        ICurrentUser currentUser,
        IAuditContext auditContext,
        ILogger<UserService> logger)
    {
        _accounts = accounts;
        _reference = reference;
        _unitOfWork = unitOfWork;
        _passwordHasher = passwordHasher;
        _clock = clock;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _logger = logger;
    }

    public async Task<ServiceResult<ConsoleUserDto>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!IsAdministrator())
        {
            return ServiceResult<ConsoleUserDto>.Forbidden();
        }

        return await ReadAsync(id, cancellationToken) is { } user
            ? ServiceResult<ConsoleUserDto>.Ok(user)
            : ServiceResult<ConsoleUserDto>.NotFound();
    }

    public async Task<ServiceResult<ConsoleUserDto>> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!IsAdministrator())
        {
            return ServiceResult<ConsoleUserDto>.Forbidden();
        }

        if (!ReasonRules.IsValid(request.Reason))
        {
            return ServiceResult<ConsoleUserDto>.Invalid(ErrorCodes.ReasonRequired, ReasonMessage);
        }

        var roles = DistinctRoles(request.Roles);
        if (CheckRoles<ConsoleUserDto>(roles, NoRoles) is { } roleProblem)
        {
            return roleProblem;
        }

        var institution = await ResolveInstitutionAsync<ConsoleUserDto>(roles, request.InstitutionCode, cancellationToken);
        if (institution.Problem is { } institutionProblem)
        {
            return institutionProblem;
        }

        var profile = AccountProfile.From(request.Email, request.UserName, request.FirstName, request.LastName, request.PhoneNumber);
        if (!AccountRules.IsValidUserName(profile.UserName))
        {
            return Field<ConsoleUserDto>("userName", AuthFieldLimits.UserNameMessage);
        }

        if (!AccountRules.IsStrongPassword(request.Password, profile.Email, profile.UserName))
        {
            return ServiceResult<ConsoleUserDto>.Invalid(AuthErrorCodes.WeakPassword, WeakPasswordMessage);
        }

        if (await _accounts.EmailExistsAsync(profile.Email, cancellationToken))
        {
            return ServiceResult<ConsoleUserDto>.Conflict(UserErrorCodes.EmailTaken, "There is already a user with this email.");
        }

        if (await _accounts.UserNameExistsAsync(profile.UserName, cancellationToken))
        {
            return ServiceResult<ConsoleUserDto>.Conflict(UserErrorCodes.UserNameTaken, "There is already a user with this username.");
        }

        var appRoles = await LoadRolesAsync(roles, cancellationToken);

        // The administrator vouches for the address, as for every staff account.
        var user = AppUserFactory.Create(profile, request.Password, appRoles, _passwordHasher, emailVerifiedAt: _clock.UtcNow);
        user.MustChangePassword = request.MustChangePassword;
        user.InstitutionId = institution.Id;
        _accounts.AddUser(user);

        _auditContext.Reason = request.Reason.Trim();
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Console user {UserId} created by {ActorUserId} with roles {Roles}", user.Id, _currentUser.UserId, roles);

        return ServiceResult<ConsoleUserDto>.Ok(await ReadRequiredAsync(user.Id, cancellationToken), "User added.");
    }

    public async Task<ServiceResult<ConsoleUserDto>> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!IsAdministrator())
        {
            return ServiceResult<ConsoleUserDto>.Forbidden();
        }

        var user = await FindConsoleUserAsync(id, cancellationToken);
        if (user is null)
        {
            return ServiceResult<ConsoleUserDto>.NotFound();
        }

        if (!ReasonRules.IsValid(request.Reason))
        {
            return ServiceResult<ConsoleUserDto>.Invalid(ErrorCodes.ReasonRequired, ReasonMessage);
        }

        var currentRoles = RolesOf(user);
        var roles = DistinctRoles(request.Roles);
        if (CheckRoles<ConsoleUserDto>(roles, currentRoles) is { } roleProblem)
        {
            return roleProblem;
        }

        var institution = await ResolveInstitutionAsync<ConsoleUserDto>(roles, request.InstitutionCode, cancellationToken);
        if (institution.Problem is { } institutionProblem)
        {
            return institutionProblem;
        }

        var wasActiveAdmin = user.IsActive && currentRoles.Overlaps(RoleConstants.AdministratorRoles);
        var willBeActiveAdmin = request.IsActive && roles.Overlaps(RoleConstants.AdministratorRoles);
        if (user.Id == _currentUser.UserId && (!request.IsActive || (wasActiveAdmin && !willBeActiveAdmin)))
        {
            return ServiceResult<ConsoleUserDto>.Invalid(UserErrorCodes.CannotChangeSelf,
                "You cannot remove your own administrator role or deactivate yourself.");
        }

        if (wasActiveAdmin && !willBeActiveAdmin
            && await _accounts.CountOtherActiveUsersInRolesAsync(RoleConstants.AdministratorRoles, user.Id, cancellationToken) == 0)
        {
            return ServiceResult<ConsoleUserDto>.Invalid(UserErrorCodes.LastAdmin, "There must be at least one active Program Administrator.");
        }

        // Only a Super Administrator changes a sign-in email. Leaving it out, or sending the current one, changes nothing.
        var newEmail = string.IsNullOrWhiteSpace(request.Email) ? null : AccountRules.NormalizeEmail(request.Email);
        if (newEmail is not null && newEmail != user.Email)
        {
            if (!IsSuperAdministrator())
            {
                return ServiceResult<ConsoleUserDto>.Forbidden();
            }

            if (!AccountRules.IsEmail(newEmail, AuthFieldLimits.Email))
            {
                return Field<ConsoleUserDto>("email", "Enter a valid email address.");
            }

            if (await _accounts.EmailExistsAsync(newEmail, cancellationToken))
            {
                return ServiceResult<ConsoleUserDto>.Conflict(UserErrorCodes.EmailTaken, "There is already a user with this email.");
            }

            user.Email = newEmail;
        }

        user.FirstName = request.FirstName.Trim();
        user.LastName = request.LastName.Trim();
        user.DisplayName = AccountRules.DisplayName(user.FirstName, user.LastName);
        user.PhoneNumber = AccountRules.NormalizePhone(request.PhoneNumber);
        user.InstitutionId = institution.Id;
        await ReplaceRolesAsync(user, roles, cancellationToken);

        if (user.IsActive && !request.IsActive)
        {
            // A deactivated user is signed out everywhere: refresh fails for an inactive account, and the tokens end too.
            RevokeAll(await _accounts.FindActiveRefreshTokensAsync(user.Id, sessionId: null, cancellationToken));
        }

        user.IsActive = request.IsActive;

        _auditContext.Reason = request.Reason.Trim();
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ServiceResult<ConsoleUserDto>.Ok(await ReadRequiredAsync(user.Id, cancellationToken), "Changes saved.");
    }

    public async Task<ServiceResult<TemporaryPasswordDto>> ResetPasswordAsync(Guid id, ReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!IsAdministrator())
        {
            return ServiceResult<TemporaryPasswordDto>.Forbidden();
        }

        var user = await FindConsoleUserAsync(id, cancellationToken);
        if (user is null)
        {
            return ServiceResult<TemporaryPasswordDto>.NotFound();
        }

        if (!ReasonRules.IsValid(request.Reason))
        {
            return ServiceResult<TemporaryPasswordDto>.Invalid(ErrorCodes.ReasonRequired, ReasonMessage);
        }

        if (RolesOf(user).Contains(RoleConstants.SuperAdministrator) && !IsSuperAdministrator())
        {
            return ServiceResult<TemporaryPasswordDto>.Forbidden("Only a Super Administrator can reset a Super Administrator's password.");
        }

        var temporaryPassword = NewTemporaryPassword();
        user.PasswordHash = _passwordHasher.HashPassword(user, temporaryPassword);
        user.MustChangePassword = true;
        user.FailedLoginCount = 0;
        user.LockoutEndAt = null;
        RevokeAll(await _accounts.FindActiveRefreshTokensAsync(user.Id, sessionId: null, cancellationToken));

        _auditContext.Reason = request.Reason.Trim();
        _auditContext.AddAction(PasswordResetAction, nameof(AppUser), user.Id);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var dto = new TemporaryPasswordDto(await ReadRequiredAsync(user.Id, cancellationToken), temporaryPassword);
        return ServiceResult<TemporaryPasswordDto>.Ok(dto, "Password reset.");
    }

    /// <summary>
    /// Role keys must be console roles; the Institution User role stands alone; only a Super Administrator gives or takes
    /// the Super Administrator role.
    /// </summary>
    private ServiceResult<T>? CheckRoles<T>(HashSet<string> roles, IReadOnlySet<string> currentRoles)
    {
        if (roles.Count == 0)
        {
            return Field<T>("roles", "Choose at least one role.");
        }

        if (roles.Any(role => !RoleConstants.ConsoleRoles.Contains(role, StringComparer.Ordinal)))
        {
            return Field<T>("roles", "Choose console roles only.");
        }

        if (roles.Contains(RoleConstants.InstitutionUser) && roles.Count > 1)
        {
            return ServiceResult<T>.Invalid(UserErrorCodes.RoleConflict, "The Institution User role cannot be combined with staff roles.");
        }

        var touchesSuperAdmin = roles.Contains(RoleConstants.SuperAdministrator) || currentRoles.Contains(RoleConstants.SuperAdministrator);
        if (touchesSuperAdmin && !IsSuperAdministrator())
        {
            return ServiceResult<T>.Forbidden("Only a Super Administrator can give, take or change a Super Administrator.");
        }

        return null;
    }

    /// <summary>An Institution User needs a known college; staff users never have one.</summary>
    private async Task<(Guid? Id, ServiceResult<T>? Problem)> ResolveInstitutionAsync<T>(
        HashSet<string> roles, string? institutionCode, CancellationToken cancellationToken)
    {
        var needsCollege = roles.Contains(RoleConstants.InstitutionUser);
        var code = string.IsNullOrWhiteSpace(institutionCode) ? null : institutionCode.Trim();
        var problem = ServiceResult<T>.Invalid(UserErrorCodes.InstitutionRequired, "Institution users need a college; staff users cannot have one.");

        if (!needsCollege)
        {
            return code is null ? (null, null) : (null, problem);
        }

        var id = code is null ? null : await _reference.FindInstitutionIdAsync(code, cancellationToken);
        return id is null ? (null, problem) : (id, null);
    }

    private async Task ReplaceRolesAsync(AppUser user, HashSet<string> roles, CancellationToken cancellationToken)
    {
        foreach (var userRole in user.UserRoles.Where(r => !roles.Contains(r.Role.Name)).ToList())
        {
            user.UserRoles.Remove(userRole);
            _accounts.RemoveUserRole(userRole);
        }

        var missing = roles.Except(user.UserRoles.Select(r => r.Role.Name), StringComparer.Ordinal).ToList();
        foreach (var role in await LoadRolesAsync(missing, cancellationToken))
        {
            user.UserRoles.Add(new AppUserRole { User = user, Role = role, RoleId = role.Id });
        }
    }

    private async Task<IReadOnlyList<AppRole>> LoadRolesAsync(IReadOnlyCollection<string> names, CancellationToken cancellationToken)
    {
        if (names.Count == 0)
        {
            return [];
        }

        var roles = await _accounts.FindRolesAsync(names, cancellationToken);

        // Roles are seeded (B4); a missing one is a broken deployment, not a user error.
        return roles.Count == names.Count
            ? roles
            : throw new InvalidOperationException($"Roles not seeded: {string.Join(", ", names.Except(roles.Select(r => r.Name)))}.");
    }

    /// <summary>A console account with its roles, tracked for a change; null for portal accounts and unknown ids.</summary>
    private async Task<AppUser?> FindConsoleUserAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await _accounts.FindUserByIdAsync(id, cancellationToken);
        return user is not null && RolesOf(user).Overlaps(RoleConstants.ConsoleRoles) ? user : null;
    }

    private async Task<ConsoleUserDto?> ReadAsync(Guid id, CancellationToken cancellationToken) =>
        await _accounts.GetConsoleUserAsync(id, cancellationToken) is { } row ? UserGridService.ToRow(row) : null;

    private async Task<ConsoleUserDto> ReadRequiredAsync(Guid id, CancellationToken cancellationToken) =>
        await ReadAsync(id, cancellationToken)
            ?? throw new InvalidOperationException($"Console user {id} could not be read back after saving.");

    private void RevokeAll(IEnumerable<RefreshToken> tokens)
    {
        var now = _clock.UtcNow;
        foreach (var token in tokens)
        {
            token.RevokedAt = now;
        }
    }

    private static HashSet<string> RolesOf(AppUser user) =>
        new(Auth.AccountSessionFactory.RolesOf(user), StringComparer.Ordinal);

    private static HashSet<string> DistinctRoles(IEnumerable<string>? roles) =>
        new((roles ?? []).Where(role => !string.IsNullOrWhiteSpace(role)).Select(role => role.Trim()), StringComparer.Ordinal);

    private static ServiceResult<T> Field<T>(string field, string message) =>
        ServiceResult<T>.ValidationFailed(new Dictionary<string, string[]> { [field] = [message] }, message);

    /// <summary>"Temp-" and ten random characters with letters and digits: passes the password rule, typed once.</summary>
    private static string NewTemporaryPassword()
    {
        var letters = RandomNumberGenerator.GetItems<char>(TemporaryLetters, TemporaryLetterCount);
        var digits = RandomNumberGenerator.GetItems<char>(TemporaryDigits, TemporaryDigitCount);
        char[] body = [.. letters, .. digits];
        RandomNumberGenerator.Shuffle<char>(body);
        return TemporaryPrefix + new string(body);
    }

    private bool IsAdministrator() => RoleConstants.AdministratorRoles.Any(_currentUser.IsInRole);

    private bool IsSuperAdministrator() => _currentUser.IsInRole(RoleConstants.SuperAdministrator);
}
