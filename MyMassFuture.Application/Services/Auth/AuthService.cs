using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Auth;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.DTOs.Auth;

namespace MyMassFuture.Application.Services.Auth;

/// <inheritdoc cref="IAuthService"/>
/// <remarks>
/// Follows axcces-manager <c>AccountService.LoginAsync</c> and <c>RefreshTokenAsync</c> (lockout, rotation with a grace
/// period for a second tab), without HTTP types: the controller owns the cookie.
/// </remarks>
public sealed class AuthService : IAuthService
{
    // Verified against when the email is unknown, so a wrong email takes as long as a wrong password.
    private static string? s_timingHash;

    private readonly IAccountRepository _accounts;
    private readonly IUnitOfWork _unitOfWork;
    private readonly AccountSessionFactory _sessions;
    private readonly IPasswordHasher<AppUser> _passwordHasher;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly AuthSettings _auth;
    private readonly JwtSettings _jwt;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        IAccountRepository accounts,
        IUnitOfWork unitOfWork,
        AccountSessionFactory sessions,
        IPasswordHasher<AppUser> passwordHasher,
        IClock clock,
        ICurrentUser currentUser,
        IAuditContext auditContext,
        IOptions<AuthSettings> authOptions,
        IOptions<JwtSettings> jwtOptions,
        ILogger<AuthService> logger)
    {
        _accounts = accounts;
        _unitOfWork = unitOfWork;
        _sessions = sessions;
        _passwordHasher = passwordHasher;
        _clock = clock;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _auth = authOptions.Value;
        _jwt = jwtOptions.Value;
        _logger = logger;
    }

    public Task<ServiceResult<AuthSession<MeDto>>> SignInPortalAsync(LoginRequest request, CancellationToken cancellationToken) =>
        SignInAsync<MeDto>(request, AppNames.Portal, cancellationToken);

    public Task<ServiceResult<AuthSession<ConsoleMeDto>>> SignInConsoleAsync(LoginRequest request, CancellationToken cancellationToken) =>
        SignInAsync<ConsoleMeDto>(request, AppNames.Console, cancellationToken);

    public Task<ServiceResult<AuthSession<MeDto>>> RefreshPortalAsync(string? refreshToken, CancellationToken cancellationToken) =>
        RefreshAsync<MeDto>(refreshToken, AppNames.Portal, cancellationToken);

    public Task<ServiceResult<AuthSession<ConsoleMeDto>>> RefreshConsoleAsync(string? refreshToken, CancellationToken cancellationToken) =>
        RefreshAsync<ConsoleMeDto>(refreshToken, AppNames.Console, cancellationToken);

    public async Task<ServiceResult> SignOutAsync(string? refreshToken, CancellationToken cancellationToken)
    {
        if (_currentUser.UserId is not { } userId)
        {
            return ServiceResult.Ok("You are signed out.");
        }

        var sessionIds = new HashSet<Guid>();
        if (_currentUser.SessionId is { } currentSession)
        {
            sessionIds.Add(currentSession);
        }

        if (IsPlausibleToken(refreshToken)
            && await _accounts.FindRefreshTokenAsync(SecureToken.Hash(refreshToken!), cancellationToken) is { } cookieToken
            && cookieToken.UserId == userId)
        {
            sessionIds.Add(cookieToken.SessionId);
        }

        var revoked = 0;
        foreach (var sessionId in sessionIds)
        {
            revoked += RevokeAll(await _accounts.FindActiveRefreshTokensAsync(userId, sessionId, cancellationToken));
        }

        // Signing out of the console also ends the impersonation sessions the staff user started.
        if (_currentUser.App == AppNames.Console)
        {
            revoked += RevokeAll(await _accounts.FindActiveImpersonationTokensAsync(userId, cancellationToken));
        }

        if (revoked > 0)
        {
            _auditContext.AddAction(AuthAuditActions.SignedOut, nameof(AppUser), userId);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return ServiceResult.Ok("You are signed out.");
    }

    public async Task<ServiceResult<MeDto>> GetPortalMeAsync(CancellationToken cancellationToken)
    {
        if (_currentUser.UserId is not { } userId)
        {
            return ServiceResult<MeDto>.NotFound(AuthMessages.AccountNotFound);
        }

        var me = _currentUser.IsPreview
            ? _currentUser.StudentId is { } studentId ? await _sessions.GetPreviewMeAsync(userId, studentId, cancellationToken) : null
            : await _sessions.GetPortalMeAsync(userId, cancellationToken);

        if (me is not null
            && _currentUser.IsImpersonating
            && _currentUser.SessionId is { } sessionId
            && await _accounts.GetImpersonationAsync(userId, sessionId, cancellationToken) is { } impersonation)
        {
            me = me with { Impersonation = new MeImpersonationDto(impersonation.ImpersonatorDisplayName, impersonation.EndsAt) };
        }

        return me is null ? ServiceResult<MeDto>.NotFound(AuthMessages.AccountNotFound) : ServiceResult<MeDto>.Ok(me);
    }

    public async Task<ServiceResult<ConsoleMeDto>> GetConsoleMeAsync(CancellationToken cancellationToken)
    {
        var me = _currentUser.UserId is { } userId ? await _sessions.GetConsoleMeAsync(userId, cancellationToken) : null;
        return me is null ? ServiceResult<ConsoleMeDto>.NotFound(AuthMessages.AccountNotFound) : ServiceResult<ConsoleMeDto>.Ok(me);
    }

    public Task<bool> IsCurrentStudentLinkedAsync(CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId || _currentUser.UserId is not { } userId)
        {
            return Task.FromResult(false);
        }

        return _accounts.IsLinkedStudentAsync(studentId, _currentUser.IsPreview ? null : userId, cancellationToken);
    }

    private async Task<ServiceResult<AuthSession<TUser>>> SignInAsync<TUser>(LoginRequest request, string app, CancellationToken cancellationToken)
        where TUser : class
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = _clock.UtcNow;
        var user = await FindByLoginAsync(request.UserNameOrEmail, cancellationToken);
        if (user is null)
        {
            _passwordHasher.VerifyHashedPassword(new AppUser(), s_timingHash ??= _passwordHasher.HashPassword(new AppUser(), SecureToken.Create()), request.Password);
            return ServiceResult<AuthSession<TUser>>.Invalid(AuthErrorCodes.InvalidCredentials, AuthMessages.InvalidCredentials);
        }

        if (user.LockoutEndAt > now)
        {
            return ServiceResult<AuthSession<TUser>>.Invalid(AuthErrorCodes.LockedOut, AuthMessages.LockedOut(_auth.LockoutMinutes));
        }

        var verification = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed)
        {
            return await RecordFailedPasswordAsync<TUser>(user, now, cancellationToken);
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);
        }

        // A right password on an inactive account, or on an account of the other app, gets the same answer as a wrong one.
        var roles = AccountSessionFactory.RolesOf(user);
        if (!user.IsActive || !AccountSessionFactory.CanUseApp(roles, app))
        {
            return ServiceResult<AuthSession<TUser>>.Invalid(AuthErrorCodes.InvalidCredentials, AuthMessages.InvalidCredentials);
        }

        if (app == AppNames.Portal && user.EmailVerifiedAt is null)
        {
            return ServiceResult<AuthSession<TUser>>.Invalid(AuthErrorCodes.EmailNotVerified, AuthMessages.EmailNotVerified);
        }

        user.FailedLoginCount = 0;
        user.LockoutEndAt = null;
        user.LastLoginAt = now;

        var tokens = await _sessions.IssueAsync(user, app, Guid.NewGuid(), knownScope: null, cancellationToken);
        _auditContext.AddAction(AuthAuditActions.SignedIn, nameof(AppUser), user.Id, newValue: app);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await CompleteAsync<TUser>(user, app, tokens, cancellationToken);
    }

    /// <summary>The account named by an email (it contains "@") or a username.</summary>
    private Task<AppUser?> FindByLoginAsync(string login, CancellationToken cancellationToken)
    {
        var normalized = AccountRules.NormalizeEmail(login);
        return AccountRules.IsEmailLogin(normalized)
            ? _accounts.FindUserByEmailAsync(normalized, cancellationToken)
            : _accounts.FindUserByUserNameAsync(normalized, cancellationToken);
    }

    private async Task<ServiceResult<AuthSession<TUser>>> RecordFailedPasswordAsync<TUser>(AppUser user, DateTime now, CancellationToken cancellationToken)
        where TUser : class
    {
        user.FailedLoginCount++;
        var lockedNow = user.FailedLoginCount >= _auth.MaxFailedLogins;
        if (lockedNow)
        {
            user.FailedLoginCount = 0;
            user.LockoutEndAt = now.AddMinutes(_auth.LockoutMinutes);
            _auditContext.AddAction(AuthAuditActions.LockedOut, nameof(AppUser), user.Id, newValue: user.LockoutEndAt.Value.ToString("O"));
            _logger.LogWarning("Sign-in locked for user {UserId} until {LockoutEndAt:O} after {MaxFailedLogins} failed passwords",
                user.Id, user.LockoutEndAt, _auth.MaxFailedLogins);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return lockedNow
            ? ServiceResult<AuthSession<TUser>>.Invalid(AuthErrorCodes.LockedOut, AuthMessages.LockedOut(_auth.LockoutMinutes))
            : ServiceResult<AuthSession<TUser>>.Invalid(AuthErrorCodes.InvalidCredentials, AuthMessages.InvalidCredentials);
    }

    private async Task<ServiceResult<AuthSession<TUser>>> RefreshAsync<TUser>(string? refreshToken, string app, CancellationToken cancellationToken)
        where TUser : class
    {
        if (!IsPlausibleToken(refreshToken))
        {
            return SessionEnded<TUser>();
        }

        var token = await _accounts.FindRefreshTokenAsync(SecureToken.Hash(refreshToken!), cancellationToken);
        if (token is null || token.App != app)
        {
            return SessionEnded<TUser>();
        }

        var now = _clock.UtcNow;
        if (token.RevokedAt is { } revokedAt)
        {
            // A token retired by rotation still works for a few seconds, for a second tab that refreshed at the same time.
            var inGracePeriod = token.ReplacedByTokenHash is not null && now - revokedAt <= TimeSpan.FromSeconds(_jwt.RefreshGraceSeconds);
            if (!inGracePeriod)
            {
                if (token.ReplacedByTokenHash is not null)
                {
                    await RevokeReusedSessionAsync(token, cancellationToken);
                }

                return SessionEnded<TUser>();
            }
        }

        var user = token.User;
        var roles = AccountSessionFactory.RolesOf(user);
        if (token.ExpiresAt <= now
            || !user.IsActive
            || !AccountSessionFactory.CanUseApp(roles, app)
            || (app == AppNames.Portal && user.EmailVerifiedAt is null))
        {
            return SessionEnded<TUser>();
        }

        Impersonator? impersonator = null;
        AccountScope? scope = null;
        if (token.ImpersonatorUserId is { } staffUserId)
        {
            // The staff user and the student's account are checked again, and the session keeps its end time.
            var staff = await _accounts.FindUserByIdAsync(staffUserId, cancellationToken);
            scope = await _accounts.GetScopeAsync(user.Id, cancellationToken);
            if (staff is null || !ImpersonationRules.CanImpersonate(staff, now) || !ImpersonationRules.CanBeImpersonated(user) || scope.StudentId is null)
            {
                return SessionEnded<TUser>();
            }

            impersonator = new Impersonator(staff.Id, staff.UserName, staff.DisplayName, token.ExpiresAt);
        }

        // Roles and scope are read again, so a change (a new link, a removed role) shows in the new access token.
        var tokens = await _sessions.IssueAsync(user, app, token.SessionId, scope, impersonator, cancellationToken);
        if (token.RevokedAt is null)
        {
            token.RevokedAt = now;
            token.ReplacedByTokenHash = tokens.Refresh.Hash;
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await CompleteAsync<TUser>(user, app, tokens, cancellationToken);
    }

    /// <summary>A retired token used after its grace period means it was copied: end the whole session.</summary>
    private async Task RevokeReusedSessionAsync(RefreshToken token, CancellationToken cancellationToken)
    {
        RevokeAll(await _accounts.FindActiveRefreshTokensAsync(token.UserId, token.SessionId, cancellationToken));
        _auditContext.AddAction(AuthAuditActions.RefreshTokenReused, nameof(AppUser), token.UserId, newValue: token.SessionId.ToString());
        _logger.LogWarning("Retired refresh token reused for user {UserId}; session {SessionId} revoked", token.UserId, token.SessionId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private int RevokeAll(IReadOnlyList<RefreshToken> tokens)
    {
        var now = _clock.UtcNow;
        foreach (var token in tokens)
        {
            token.RevokedAt = now;
        }

        return tokens.Count;
    }

    private async Task<ServiceResult<AuthSession<TUser>>> CompleteAsync<TUser>(
        AppUser user, string app, IssuedTokens tokens, CancellationToken cancellationToken)
        where TUser : class
    {
        var session = await _sessions.CompleteAsync<TUser>(user, app, tokens, cancellationToken)
            ?? throw new InvalidOperationException($"Account {user.Id} could not be read back after sign-in.");
        return ServiceResult<AuthSession<TUser>>.Ok(session, "Signed in.");
    }

    private static bool IsPlausibleToken(string? token) =>
        !string.IsNullOrWhiteSpace(token) && token.Length <= AuthFieldLimits.Token;

    private static ServiceResult<AuthSession<TUser>> SessionEnded<TUser>() =>
        ServiceResult<AuthSession<TUser>>.Unauthorized(AuthErrorCodes.SessionEnded, AuthMessages.SessionEnded);
}
