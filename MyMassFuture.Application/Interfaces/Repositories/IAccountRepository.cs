using MyMassFuture.Application.Models.Auth;
using MyMassFuture.Application.Models.Users;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>
/// Accounts, roles, refresh and auth tokens (axcces-manager <c>IAccountRepository</c> and <c>ITokenRepository</c>).
/// "Find" methods return tracked entities for a change; "Get" methods are read-only projections.
/// </summary>
public interface IAccountRepository
{
    /// <summary>The account with its roles, by normalized email.</summary>
    Task<AppUser?> FindUserByEmailAsync(string normalizedEmail, CancellationToken cancellationToken);

    /// <summary>The account with its roles, by normalized username.</summary>
    Task<AppUser?> FindUserByUserNameAsync(string normalizedUserName, CancellationToken cancellationToken);

    /// <summary>The account with its roles.</summary>
    Task<AppUser?> FindUserByIdAsync(Guid userId, CancellationToken cancellationToken);

    Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken cancellationToken);

    Task<bool> UserNameExistsAsync(string normalizedUserName, CancellationToken cancellationToken);

    Task<AppRole?> FindRoleAsync(string name, CancellationToken cancellationToken);

    /// <summary>The seeded roles with these names (unknown names are left out).</summary>
    Task<IReadOnlyList<AppRole>> FindRolesAsync(IReadOnlyCollection<string> names, CancellationToken cancellationToken);

    /// <summary>How many active accounts other than <paramref name="exceptUserId"/> hold any of the roles.</summary>
    Task<int> CountOtherActiveUsersInRolesAsync(IReadOnlyCollection<string> roleNames, Guid exceptUserId, CancellationToken cancellationToken);

    /// <summary>How many accounts (active or not) hold each of the roles; a role nobody holds is left out.</summary>
    /// <summary>Active users in any of <paramref name="roleNames"/>, by display name (work item assignees).</summary>
    Task<IReadOnlyList<UserRef>> GetActiveUsersInRolesAsync(IReadOnlyCollection<string> roleNames, CancellationToken cancellationToken);

    /// <summary>True when the user is active and in any of <paramref name="roleNames"/>.</summary>
    Task<bool> IsActiveInRolesAsync(Guid userId, IReadOnlyCollection<string> roleNames, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<string, int>> CountUsersByRoleAsync(IReadOnlyCollection<string> roleNames, CancellationToken cancellationToken);

    void AddUser(AppUser user);

    /// <summary>Takes a role from an account (saved as a soft delete).</summary>
    void RemoveUserRole(AppUserRole userRole);

    void AddGuardian(Guardian guardian);

    void AddRefreshToken(RefreshToken token);

    void AddAuthToken(AuthToken token);

    /// <summary>The refresh token with its account and roles, by hash.</summary>
    Task<RefreshToken?> FindRefreshTokenAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>The account's refresh tokens that are not revoked; only those of one session when <paramref name="sessionId"/> is set.</summary>
    Task<IReadOnlyList<RefreshToken>> FindActiveRefreshTokensAsync(Guid userId, Guid? sessionId, CancellationToken cancellationToken);

    /// <summary>The impersonation refresh tokens a staff user started that are not revoked (to end them at console sign-out).</summary>
    Task<IReadOnlyList<RefreshToken>> FindActiveImpersonationTokensAsync(Guid impersonatorUserId, CancellationToken cancellationToken);

    /// <summary>The staff user and end time of the account's impersonation session, or null when it is not one.</summary>
    Task<ImpersonationView?> GetImpersonationAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken);

    /// <summary>The verification or reset token with its account and roles, by hash.</summary>
    Task<AuthToken?> FindAuthTokenAsync(string tokenHash, AuthTokenPurpose purpose, CancellationToken cancellationToken);

    /// <summary>A guardian invite still in the Invited status, by token hash.</summary>
    Task<GuardianAccess?> FindInvitedGuardianAccessAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>The student record linked to the account and the account's guardian record.</summary>
    Task<AccountScope> GetScopeAsync(Guid userId, CancellationToken cancellationToken);

    Task<PortalAccountView?> GetPortalAccountAsync(Guid userId, CancellationToken cancellationToken);

    Task<ConsoleAccountView?> GetConsoleAccountAsync(Guid userId, CancellationToken cancellationToken);

    Task<StudentSummaryView?> GetStudentSummaryAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>
    /// True when the student record is LinkedByVerification or LinkedByDhe and, when <paramref name="userId"/> is set,
    /// belongs to that account. A staff preview passes no account.
    /// </summary>
    Task<bool> IsLinkedStudentAsync(Guid studentId, Guid? userId, CancellationToken cancellationToken);

    /// <summary>Every account (students, guardians and console users, active or not) as Users grid rows; read-only, composed in SQL.</summary>
    IQueryable<ConsoleUserGridSource> UserGridRows();

    /// <summary>Every console account (any console role, active or not) as Users grid rows; read-only, composed in SQL.</summary>
    IQueryable<ConsoleUserGridSource> ConsoleUserGridRows();

    /// <summary>One console account as a Users grid row, or null when it is not a console account.</summary>
    Task<ConsoleUserGridSource?> GetConsoleUserAsync(Guid userId, CancellationToken cancellationToken);
}
