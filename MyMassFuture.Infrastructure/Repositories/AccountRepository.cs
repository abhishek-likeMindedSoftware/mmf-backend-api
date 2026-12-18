using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.Auth;
using MyMassFuture.Application.Models.Users;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IAccountRepository"/>
public sealed class AccountRepository : IAccountRepository
{
    private readonly MyMassFutureDbContext _db;

    public AccountRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public Task<AppUser?> FindUserByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        UsersWithRoles().FirstOrDefaultAsync(u => u.Email == normalizedEmail, cancellationToken);

    public Task<AppUser?> FindUserByUserNameAsync(string normalizedUserName, CancellationToken cancellationToken) =>
        UsersWithRoles().FirstOrDefaultAsync(u => u.UserName == normalizedUserName, cancellationToken);

    public Task<AppUser?> FindUserByIdAsync(Guid userId, CancellationToken cancellationToken) =>
        UsersWithRoles().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

    public Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        _db.AppUsers.AnyAsync(u => u.Email == normalizedEmail, cancellationToken);

    public Task<bool> UserNameExistsAsync(string normalizedUserName, CancellationToken cancellationToken) =>
        _db.AppUsers.AnyAsync(u => u.UserName == normalizedUserName, cancellationToken);

    public Task<AppRole?> FindRoleAsync(string name, CancellationToken cancellationToken) =>
        _db.AppRoles.FirstOrDefaultAsync(r => r.Name == name, cancellationToken);

    public async Task<IReadOnlyList<AppRole>> FindRolesAsync(IReadOnlyCollection<string> names, CancellationToken cancellationToken) =>
        await _db.AppRoles.Where(r => names.Contains(r.Name)).ToListAsync(cancellationToken);

    public Task<int> CountOtherActiveUsersInRolesAsync(IReadOnlyCollection<string> roleNames, Guid exceptUserId, CancellationToken cancellationToken) =>
        _db.AppUsers.CountAsync(
            u => u.Id != exceptUserId && u.IsActive && u.UserRoles.Any(r => roleNames.Contains(r.Role.Name)),
            cancellationToken);

    public async Task<IReadOnlyList<UserRef>> GetActiveUsersInRolesAsync(IReadOnlyCollection<string> roleNames, CancellationToken cancellationToken) =>
        await _db.AppUsers.AsNoTracking()
            .Where(u => u.IsActive && u.UserRoles.Any(r => roleNames.Contains(r.Role.Name)))
            .OrderBy(u => u.DisplayName)
            .Select(u => new UserRef(u.Id, u.DisplayName))
            .ToListAsync(cancellationToken);

    public Task<bool> IsActiveInRolesAsync(Guid userId, IReadOnlyCollection<string> roleNames, CancellationToken cancellationToken) =>
        _db.AppUsers.AnyAsync(u => u.Id == userId && u.IsActive && u.UserRoles.Any(r => roleNames.Contains(r.Role.Name)), cancellationToken);

    public async Task<IReadOnlyDictionary<string, int>> CountUsersByRoleAsync(IReadOnlyCollection<string> roleNames, CancellationToken cancellationToken) =>
        await _db.AppUserRoles
            .AsNoTracking()
            .Where(r => roleNames.Contains(r.Role.Name))
            .GroupBy(r => r.Role.Name)
            .Select(g => new { Role = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Role, x => x.Count, StringComparer.Ordinal, cancellationToken);

    public void AddUser(AppUser user) => _db.AppUsers.Add(user);

    public void RemoveUserRole(AppUserRole userRole) => _db.AppUserRoles.Remove(userRole);

    public void AddGuardian(Guardian guardian) => _db.Guardians.Add(guardian);

    public void AddRefreshToken(RefreshToken token) => _db.RefreshTokens.Add(token);

    public void AddAuthToken(AuthToken token) => _db.AuthTokens.Add(token);

    public Task<RefreshToken?> FindRefreshTokenAsync(string tokenHash, CancellationToken cancellationToken) =>
        _db.RefreshTokens
            .Include(t => t.User).ThenInclude(u => u.UserRoles).ThenInclude(r => r.Role)
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

    public async Task<IReadOnlyList<RefreshToken>> FindActiveRefreshTokensAsync(Guid userId, Guid? sessionId, CancellationToken cancellationToken)
    {
        var query = _db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null);
        if (sessionId is { } id)
        {
            query = query.Where(t => t.SessionId == id);
        }

        return await query.ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RefreshToken>> FindActiveImpersonationTokensAsync(Guid impersonatorUserId, CancellationToken cancellationToken) =>
        await _db.RefreshTokens.Where(t => t.ImpersonatorUserId == impersonatorUserId && t.RevokedAt == null).ToListAsync(cancellationToken);

    // Every token of a session shares its end time (rotation keeps it), so any row of the session answers.
    public Task<ImpersonationView?> GetImpersonationAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken) =>
        _db.RefreshTokens
            .AsNoTracking()
            .Where(t => t.UserId == userId && t.SessionId == sessionId && t.ImpersonatorUserId != null)
            .OrderByDescending(t => t.ExpiresAt)
            .Select(t => new ImpersonationView(t.ImpersonatorUserId!.Value, t.ImpersonatorUser!.DisplayName, t.ExpiresAt))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<AuthToken?> FindAuthTokenAsync(string tokenHash, AuthTokenPurpose purpose, CancellationToken cancellationToken) =>
        _db.AuthTokens
            .Include(t => t.User).ThenInclude(u => u.UserRoles).ThenInclude(r => r.Role)
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash && t.Purpose == purpose, cancellationToken);

    public Task<GuardianAccess?> FindInvitedGuardianAccessAsync(string tokenHash, CancellationToken cancellationToken) =>
        _db.GuardianAccesses.FirstOrDefaultAsync(a => a.InviteTokenHash == tokenHash && a.Status == GuardianAccessStatus.Invited, cancellationToken);

    public async Task<AccountScope> GetScopeAsync(Guid userId, CancellationToken cancellationToken)
    {
        var scope = await _db.AppUsers
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new AccountScope(
                _db.Students.Where(s => s.UserId == u.Id).Select(s => (Guid?)s.Id).FirstOrDefault(),
                _db.Guardians.Where(g => g.UserId == u.Id).Select(g => (Guid?)g.Id).FirstOrDefault()))
            .FirstOrDefaultAsync(cancellationToken);

        return scope ?? new AccountScope(null, null);
    }

    public async Task<PortalAccountView?> GetPortalAccountAsync(Guid userId, CancellationToken cancellationToken)
    {
        var account = await _db.AppUsers
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new
            {
                u.Id,
                u.Email,
                u.DisplayName,
                u.EmailVerifiedAt,
                Roles = u.UserRoles.Select(r => r.Role.Name).ToList(),
                StudentId = _db.Students.Where(s => s.UserId == u.Id).Select(s => (Guid?)s.Id).FirstOrDefault(),
                // Before linking there is no record; a record this account's attempts locked still shows as Locked.
                HasLockedLinkAttempt = _db.LinkAttempts.Any(a => a.UserId == u.Id && a.CandidateStudent != null && a.CandidateStudent.LinkStatus == LinkStatus.Locked),
                GuardianId = _db.Guardians.Where(g => g.UserId == u.Id).Select(g => (Guid?)g.Id).FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (account is null)
        {
            return null;
        }

        var student = account.StudentId is { } studentId ? await GetStudentSummaryAsync(studentId, cancellationToken) : null;

        IReadOnlyList<GuardianStudentView> guardianStudents = account.GuardianId is { } guardianId
            ? await _db.GuardianAccesses
                .AsNoTracking()
                .Where(a => a.GuardianId == guardianId && a.Status == GuardianAccessStatus.Active)
                .OrderBy(a => a.Student.LastName).ThenBy(a => a.Student.FirstName)
                .Select(a => new GuardianStudentView(a.StudentId, a.Student.FirstName, a.Student.LastName, a.Student.PreferredName))
                .ToListAsync(cancellationToken)
            : [];

        return new PortalAccountView(
            account.Id,
            account.Email,
            account.DisplayName,
            account.Roles,
            account.EmailVerifiedAt,
            student,
            account.HasLockedLinkAttempt,
            account.GuardianId,
            guardianStudents);
    }

    public Task<ConsoleAccountView?> GetConsoleAccountAsync(Guid userId, CancellationToken cancellationToken) =>
        _db.AppUsers
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new ConsoleAccountView(
                u.Id,
                u.Email,
                u.DisplayName,
                u.UserRoles.Select(r => r.Role.Name).ToList(),
                u.MustChangePassword,
                u.Institution != null ? u.Institution.Code : null,
                u.Institution != null ? u.Institution.ShortName : null,
                u.Institution != null ? u.Institution.Slug : null,
                u.Institution != null ? u.Institution.Segment : null))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<StudentSummaryView?> GetStudentSummaryAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Students
            .AsNoTracking()
            .Where(s => s.Id == studentId)
            .Select(s => new StudentSummaryView(
                s.Id,
                s.LinkStatus,
                s.FirstName,
                s.LastName,
                s.PreferredName,
                s.Email,
                s.DateOfBirth,
                s.PreferredLanguage,
                s.Preference != null ? s.Preference.OnboardingCompletedAt : null,
                s.Preference != null ? s.Preference.OnboardingSkippedAt : null))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<bool> IsLinkedStudentAsync(Guid studentId, Guid? userId, CancellationToken cancellationToken) =>
        _db.Students.AnyAsync(
            s => s.Id == studentId
                && (userId == null || s.UserId == userId)
                && (s.LinkStatus == LinkStatus.LinkedByVerification || s.LinkStatus == LinkStatus.LinkedByDhe),
            cancellationToken);

    public IQueryable<ConsoleUserGridSource> UserGridRows() => ProjectUserRows(_db.AppUsers.AsNoTracking());

    public IQueryable<ConsoleUserGridSource> ConsoleUserGridRows()
    {
        var consoleRoles = RoleConstants.ConsoleRoles;
        return ProjectUserRows(_db.AppUsers.AsNoTracking()
            .Where(u => u.UserRoles.Any(r => consoleRoles.Contains(r.Role.Name))));
    }

    public Task<ConsoleUserGridSource?> GetConsoleUserAsync(Guid userId, CancellationToken cancellationToken) =>
        ConsoleUserGridRows().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

    private static IQueryable<ConsoleUserGridSource> ProjectUserRows(IQueryable<AppUser> users) =>
        users.Select(u => new ConsoleUserGridSource
        {
            Id = u.Id,
            UserName = u.UserName,
            Email = u.Email,
            FirstName = u.FirstName,
            LastName = u.LastName,
            DisplayName = u.DisplayName,
            PhoneNumber = u.PhoneNumber,
            Roles = u.UserRoles.Select(r => r.Role.Name),
            InstitutionCode = u.Institution == null ? null : u.Institution.Code,
            InstitutionShortName = u.Institution == null ? null : u.Institution.ShortName,
            InstitutionSlug = u.Institution == null ? null : u.Institution.Slug,
            InstitutionSegment = u.Institution == null ? null : u.Institution.Segment,
            IsActive = u.IsActive,
            MustChangePassword = u.MustChangePassword,
            LastSignInAt = u.LastLoginAt,
        });

    private IQueryable<AppUser> UsersWithRoles() =>
        _db.AppUsers.Include(u => u.UserRoles).ThenInclude(r => r.Role);
}
