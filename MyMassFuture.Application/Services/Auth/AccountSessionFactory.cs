using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Auth;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Auth;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Users;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Auth;

/// <summary>
/// The steps every sign-in shares (password sign-in, refresh, guardian registration, demo personas): issue the token
/// pair, record the session, name the audit actor, and build <see cref="MeDto"/> or <see cref="ConsoleMeDto"/>.
/// </summary>
public sealed class AccountSessionFactory
{
    private readonly IAccountRepository _accounts;
    private readonly ITokenService _tokens;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly IAppEnvironment _environment;

    public AccountSessionFactory(
        IAccountRepository accounts,
        ITokenService tokens,
        IClock clock,
        ICurrentUser currentUser,
        IAuditContext auditContext,
        IAppEnvironment environment)
    {
        _accounts = accounts;
        _tokens = tokens;
        _clock = clock;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _environment = environment;
    }

    /// <summary>The role names of a loaded account.</summary>
    public static IReadOnlyList<string> RolesOf(AppUser user) =>
        user.UserRoles.Select(r => r.Role.Name).Distinct(StringComparer.Ordinal).ToArray();

    /// <summary>True when the account holds a role of <paramref name="app"/>.</summary>
    public static bool CanUseApp(IReadOnlyList<string> roles, string app) =>
        (app == AppNames.Portal ? RoleConstants.PortalRoles : RoleConstants.ConsoleRoles).Any(roles.Contains);

    /// <summary>
    /// Adds the refresh token row of a new (or rotated) session, makes the account the audit actor of the next save, and
    /// returns the token pair. Nothing is saved: the caller saves once, then builds the user with
    /// <see cref="CompleteAsync{TUser}"/>. Pass <paramref name="knownScope"/> for an account that is not saved yet.
    /// </summary>
    public Task<IssuedTokens> IssueAsync(
        AppUser user, string app, Guid sessionId, AccountScope? knownScope, CancellationToken cancellationToken) =>
        IssueAsync(user, app, sessionId, knownScope, impersonator: null, cancellationToken);

    /// <summary>
    /// <see cref="IssueAsync(AppUser, string, Guid, AccountScope?, CancellationToken)"/>; with <paramref name="impersonator"/> the session is a staff impersonation of <paramref name="user"/>: both tokens
    /// end by <see cref="Impersonator.EndsAt"/>, the row keeps the staff user, and the staff user is the audit actor.
    /// </summary>
    public async Task<IssuedTokens> IssueAsync(
        AppUser user, string app, Guid sessionId, AccountScope? knownScope, Impersonator? impersonator, CancellationToken cancellationToken)
    {
        var roles = RolesOf(user);
        var scope = knownScope ?? await _accounts.GetScopeAsync(user.Id, cancellationToken);

        var subject = new TokenSubject(
            user.Id,
            user.UserName,
            user.Email,
            roles,
            roles.Contains(RoleConstants.Student) ? scope.StudentId : null,
            roles.Contains(RoleConstants.Guardian) ? scope.GuardianId : null,
            roles.Contains(RoleConstants.InstitutionUser) ? user.InstitutionId : null);

        var access = _tokens.CreateAccessToken(subject, app, sessionId, impersonator);
        var refresh = _tokens.CreateRefreshToken(app, impersonator?.EndsAt);

        _accounts.AddRefreshToken(new RefreshToken
        {
            UserId = user.Id,
            SessionId = sessionId,
            TokenHash = refresh.Hash,
            App = app,
            ExpiresAt = refresh.ExpiresAt,
            CreatedByIpHash = _currentUser.IpAddress is { } ip ? SecureToken.Hash(ip) : null,
            ImpersonatorUserId = impersonator?.UserId,
        });

        if (impersonator is null)
        {
            ActAs(user, roles, scope);
        }
        else
        {
            _auditContext.ActAs(new AuditActor(
                ActorType.Staff, ActorIdentity.IdFor(ActorType.Staff, impersonator.UserName, impersonator.UserId, null, null), impersonator.UserId, user.Id));
        }

        return new IssuedTokens(access, refresh, impersonator);
    }

    /// <summary>Records the next save as <paramref name="user"/> (the caller of an anonymous endpoint is not signed in yet).</summary>
    public void ActAs(AppUser user, IReadOnlyList<string> roles, AccountScope scope)
    {
        var type = ActorIdentity.TypeFor(roles, usedByStaff: false);
        _auditContext.ActAs(new AuditActor(type, ActorIdentity.IdFor(type, user.UserName, user.Id, scope.StudentId, scope.GuardianId), user.Id));
    }

    /// <summary>The session for the response, after the caller saved. Null when the account cannot be read back.</summary>
    public async Task<AuthSession<TUser>?> CompleteAsync<TUser>(
        AppUser user, string app, IssuedTokens tokens, CancellationToken cancellationToken)
        where TUser : class
    {
        object? me = app == AppNames.Portal
            ? await GetPortalMeAsync(user.Id, cancellationToken)
            : await GetConsoleMeAsync(user.Id, cancellationToken);

        if (me is MeDto portalMe && tokens.Impersonator is { } impersonator)
        {
            me = portalMe with { Impersonation = new MeImpersonationDto(impersonator.DisplayName, impersonator.EndsAt) };
        }

        return me is TUser typed
            ? new AuthSession<TUser>(app, tokens.Access.Token, tokens.Access.ExpiresAt, tokens.Refresh.Token, tokens.Refresh.ExpiresAt, typed)
            : null;
    }

    public async Task<MeDto?> GetPortalMeAsync(Guid userId, CancellationToken cancellationToken)
    {
        var view = await _accounts.GetPortalAccountAsync(userId, cancellationToken);
        if (view is null)
        {
            return null;
        }

        var roles = view.Roles.Where(RoleConstants.PortalRoles.Contains).ToArray();

        MeStudentDto? student = null;
        if (roles.Contains(RoleConstants.Student))
        {
            student = view.Student is { } record
                ? ToMeStudent(record)
                : new MeStudentDto(
                    null,
                    view.HasLockedLinkAttempt ? LinkStatus.Locked : LinkStatus.NotLinked,
                    null,
                    null,
                    false,
                    false,
                    EmailComposer.DefaultLanguage);
        }

        MeGuardianDto? guardian = null;
        if (roles.Contains(RoleConstants.Guardian) && view.GuardianId is { } guardianId)
        {
            guardian = new MeGuardianDto(
                guardianId,
                view.GuardianStudents.Select(s => new MeGuardianStudentDto(s.StudentId, DisplayNameOf(s.PreferredName, s.FirstName, s.LastName))).ToArray());
        }

        return new MeDto(view.UserId, view.Email, view.DisplayName, roles, view.EmailVerifiedAt.HasValue, student, guardian, IsPreview: false);
    }

    /// <summary>
    /// <see cref="MeDto"/> for a staff "View as student" token: the student being viewed, read-only. The user id stays
    /// the staff user's, so the portal never mistakes the preview for the student's own session.
    /// </summary>
    public async Task<MeDto?> GetPreviewMeAsync(Guid staffUserId, Guid studentId, CancellationToken cancellationToken)
    {
        var record = await _accounts.GetStudentSummaryAsync(studentId, cancellationToken);
        return record is null
            ? null
            : new MeDto(
                staffUserId,
                record.Email ?? string.Empty,
                DisplayNameOf(record.PreferredName, record.FirstName, record.LastName),
                [RoleConstants.Student],
                EmailVerified: true,
                ToMeStudent(record),
                Guardian: null,
                IsPreview: true);
    }

    public async Task<ConsoleMeDto?> GetConsoleMeAsync(Guid userId, CancellationToken cancellationToken)
    {
        var view = await _accounts.GetConsoleAccountAsync(userId, cancellationToken);
        if (view is null)
        {
            return null;
        }

        var institution = view is { InstitutionCode: { } code, InstitutionShortName: { } shortName, InstitutionSlug: { } slug, InstitutionSegment: { } segment }
            ? new InstitutionRef(code, shortName, slug, segment)
            : null;

        var roles = view.Roles.Where(RoleConstants.ConsoleRoles.Contains).ToArray();
        return new ConsoleMeDto(
            view.UserId,
            view.Email,
            view.DisplayName,
            roles.Select(role => new RoleRef(role, RoleConstants.DisplayName(role))).ToArray(),
            BuiltInRoles.PermissionsOf(roles),
            institution,
            view.MustChangePassword,
            _environment.EnvironmentName,
            _environment.DemoEnabled);
    }

    private MeStudentDto ToMeStudent(StudentSummaryView record) => new(
        record.StudentId,
        record.LinkStatus,
        record.PreferredName,
        record.DateOfBirth.AddYears(18) > _clock.EasternToday,
        record.OnboardingCompletedAt.HasValue,
        record.OnboardingSkippedAt.HasValue,
        record.PreferredLanguage);

    private static string DisplayNameOf(string? preferredName, string firstName, string lastName) =>
        $"{(string.IsNullOrWhiteSpace(preferredName) ? firstName : preferredName)} {lastName}";
}

/// <summary>The token pair of a session being started; the refresh token row is already added. <see cref="Impersonator"/> is set for a staff impersonation session.</summary>
public sealed record IssuedTokens(IssuedAccessToken Access, IssuedRefreshToken Refresh, Impersonator? Impersonator = null);
