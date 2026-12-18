using Microsoft.AspNetCore.Identity;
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
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Auth;

/// <inheritdoc cref="IAccountService"/>
public sealed class AccountService : IAccountService
{
    private readonly IAccountRepository _accounts;
    private readonly IUnitOfWork _unitOfWork;
    private readonly AccountSessionFactory _sessions;
    private readonly IPasswordHasher<AppUser> _passwordHasher;
    private readonly IEmailComposer _emailComposer;
    private readonly INotificationSender _notificationSender;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly AuthSettings _auth;
    private readonly AppLinkSettings _links;

    public AccountService(
        IAccountRepository accounts,
        IUnitOfWork unitOfWork,
        AccountSessionFactory sessions,
        IPasswordHasher<AppUser> passwordHasher,
        IEmailComposer emailComposer,
        INotificationSender notificationSender,
        IClock clock,
        ICurrentUser currentUser,
        IAuditContext auditContext,
        IOptions<AuthSettings> authOptions,
        IOptions<AppLinkSettings> linkOptions)
    {
        _accounts = accounts;
        _unitOfWork = unitOfWork;
        _sessions = sessions;
        _passwordHasher = passwordHasher;
        _emailComposer = emailComposer;
        _notificationSender = notificationSender;
        _clock = clock;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _auth = authOptions.Value;
        _links = linkOptions.Value;
    }

    public async Task<ServiceResult<RegisterResponse>> RegisterStudentAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var profile = AccountProfile.From(request.Email, request.UserName, request.FirstName, request.LastName, request.PhoneNumber);
        if (await CheckNewAccountAsync<RegisterResponse>(profile, request.Password, cancellationToken) is { } problem)
        {
            return problem;
        }

        var user = await NewUserAsync(profile, request.Password, RoleConstants.Student, emailVerifiedAt: null, cancellationToken);
        var token = NewAuthToken(user, AuthTokenPurpose.EmailVerification, TimeSpan.FromHours(_auth.EmailVerificationHours));

        // Composed before saving, so a missing template fails without leaving an account nobody can verify.
        var verificationEmail = await ComposeLinkEmailAsync(EmailTemplateCodes.VerifyEmail, user, _links.PortalUrl, "verify-email", token, cancellationToken);

        _sessions.ActAs(user, [RoleConstants.Student], new AccountScope(null, null));
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        var sent = await _notificationSender.SendEmailAsync(verificationEmail, cancellationToken);

        return ServiceResult<RegisterResponse>.Ok(
            new RegisterResponse(user.Id, EmailVerificationRequired: true),
            sent.Sent ? "Check your email to confirm your account." : "Your account was created, but we could not send the confirmation email. Contact DHE for help.");
    }

    public async Task<ServiceResult<AuthSession<MeDto>>> RegisterGuardianAsync(GuardianRegisterRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var invite = await _accounts.FindInvitedGuardianAccessAsync(SecureToken.Hash(request.InviteToken), cancellationToken);
        if (invite is null || invite.ExpiresAt is null || invite.ExpiresAt <= _clock.UtcNow)
        {
            return ServiceResult<AuthSession<MeDto>>.Invalid(GuardianErrorCodes.InviteExpired, AuthMessages.InviteExpired);
        }

        var profile = AccountProfile.From(request.Email, request.UserName, request.FirstName, request.LastName, request.PhoneNumber);
        if (!string.Equals(AccountRules.NormalizeEmail(invite.InviteEmail), profile.Email, StringComparison.Ordinal))
        {
            return ServiceResult<AuthSession<MeDto>>.Invalid(GuardianErrorCodes.InviteEmailMismatch, AuthMessages.InviteEmailMismatch);
        }

        if (await CheckNewAccountAsync<AuthSession<MeDto>>(profile, request.Password, cancellationToken) is { } problem)
        {
            return problem;
        }

        var now = _clock.UtcNow;

        // The invite reached this address, so the email counts as verified.
        var user = await NewUserAsync(profile, request.Password, RoleConstants.Guardian, now, cancellationToken);
        user.LastLoginAt = now;

        var guardian = new Guardian
        {
            Id = Guid.NewGuid(),
            FirstName = profile.FirstName,
            LastName = profile.LastName,
            Email = profile.Email,
            MobilePhone = profile.PhoneNumber,
            UserId = user.Id,
        };
        _accounts.AddGuardian(guardian);

        var tokens = await _sessions.IssueAsync(user, AppNames.Portal, Guid.NewGuid(), new AccountScope(null, guardian.Id), cancellationToken);
        _auditContext.AddAction(AuthAuditActions.SignedIn, nameof(AppUser), user.Id, newValue: AppNames.Portal);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var session = await _sessions.CompleteAsync<MeDto>(user, AppNames.Portal, tokens, cancellationToken)
            ?? throw new InvalidOperationException($"Account {user.Id} could not be read back after registration.");
        return ServiceResult<AuthSession<MeDto>>.Ok(session, "Your account is ready.");
    }

    public async Task<ServiceResult<VerifyEmailResponse>> VerifyEmailAsync(VerifyEmailRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var token = await FindUsableTokenAsync(request.Token, AuthTokenPurpose.EmailVerification, cancellationToken);
        if (token is null)
        {
            return ServiceResult<VerifyEmailResponse>.Invalid(AuthErrorCodes.TokenInvalid, AuthMessages.TokenInvalid);
        }

        var now = _clock.UtcNow;
        token.UsedAt = now;
        token.User.EmailVerifiedAt ??= now;

        await ActAsAsync(token.User, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<VerifyEmailResponse>.Ok(new VerifyEmailResponse(Verified: true), "Your email is confirmed.");
    }

    public async Task<ServiceResult> ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        const string answer = "If an account uses this email, we sent a link to reset the password.";
        var user = await _accounts.FindUserByEmailAsync(AccountRules.NormalizeEmail(request.Email), cancellationToken);
        if (user is null || !user.IsActive)
        {
            return ServiceResult.Ok(answer);
        }

        var token = NewAuthToken(user, AuthTokenPurpose.PasswordReset, TimeSpan.FromMinutes(_auth.PasswordResetMinutes));
        var appUrl = AccountSessionFactory.CanUseApp(AccountSessionFactory.RolesOf(user), AppNames.Console) ? _links.ConsoleUrl : _links.PortalUrl;
        var message = await ComposeLinkEmailAsync(EmailTemplateCodes.PasswordReset, user, appUrl, "reset-password", token, cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await _notificationSender.SendEmailAsync(message, cancellationToken);
        return ServiceResult.Ok(answer);
    }

    public async Task<ServiceResult> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var token = await FindUsableTokenAsync(request.Token, AuthTokenPurpose.PasswordReset, cancellationToken);
        if (token is null)
        {
            return ServiceResult.Invalid(AuthErrorCodes.TokenInvalid, AuthMessages.TokenInvalid);
        }

        var user = token.User;
        if (!AccountRules.IsStrongPassword(request.NewPassword, user.Email, user.UserName))
        {
            return ServiceResult.Invalid(AuthErrorCodes.WeakPassword, AuthMessages.WeakPassword);
        }

        var now = _clock.UtcNow;
        token.UsedAt = now;
        user.PasswordHash = _passwordHasher.HashPassword(user, request.NewPassword);
        user.MustChangePassword = false;
        user.FailedLoginCount = 0;
        user.LockoutEndAt = null;
        // The reset link reached this address, so it is verified too.
        user.EmailVerifiedAt ??= now;
        RevokeAll(await _accounts.FindActiveRefreshTokensAsync(user.Id, sessionId: null, cancellationToken), now);

        await ActAsAsync(user, cancellationToken);
        _auditContext.AddAction(AuthAuditActions.PasswordReset, nameof(AppUser), user.Id);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult.Ok("Your password is changed. Sign in with the new password.");
    }

    public async Task<ServiceResult<object>> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_currentUser.IsImpersonating)
        {
            return ServiceResult<object>.Forbidden(ImpersonationRules.StudentOnlyMessage, ErrorCodes.ImpersonationNotAllowed);
        }

        var user = _currentUser.UserId is { } userId ? await _accounts.FindUserByIdAsync(userId, cancellationToken) : null;
        if (user is null || !user.IsActive)
        {
            return ServiceResult<object>.NotFound(AuthMessages.AccountNotFound);
        }

        if (_passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword) == PasswordVerificationResult.Failed)
        {
            return ServiceResult<object>.Invalid(AuthErrorCodes.InvalidCredentials, AuthMessages.InvalidCredentials);
        }

        if (!AccountRules.IsStrongPassword(request.NewPassword, user.Email, user.UserName))
        {
            return ServiceResult<object>.Invalid(AuthErrorCodes.WeakPassword, AuthMessages.WeakPassword);
        }

        if (_passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.NewPassword) != PasswordVerificationResult.Failed)
        {
            return ServiceResult<object>.Invalid(AuthErrorCodes.PasswordReused, AuthMessages.PasswordReused);
        }

        var now = _clock.UtcNow;
        user.PasswordHash = _passwordHasher.HashPassword(user, request.NewPassword);
        user.MustChangePassword = false;

        // Other devices sign in again; the session making the change stays signed in.
        var otherSessions = (await _accounts.FindActiveRefreshTokensAsync(user.Id, sessionId: null, cancellationToken))
            .Where(t => t.SessionId != _currentUser.SessionId)
            .ToList();
        RevokeAll(otherSessions, now);

        _auditContext.AddAction(AuthAuditActions.PasswordChanged, nameof(AppUser), user.Id);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        object? me = _currentUser.App == AppNames.Console
            ? await _sessions.GetConsoleMeAsync(user.Id, cancellationToken)
            : await _sessions.GetPortalMeAsync(user.Id, cancellationToken);
        return me is null
            ? ServiceResult<object>.NotFound(AuthMessages.AccountNotFound)
            : ServiceResult<object>.Ok(me, "Your password is changed.");
    }

    /// <summary>A bad username, a weak password, or an email or username already taken; null when the account can be made.</summary>
    private async Task<ServiceResult<T>?> CheckNewAccountAsync<T>(AccountProfile profile, string password, CancellationToken cancellationToken)
    {
        if (!AccountRules.IsValidUserName(profile.UserName))
        {
            return ServiceResult<T>.ValidationFailed(new Dictionary<string, string[]> { ["userName"] = [AuthFieldLimits.UserNameMessage] });
        }

        if (!AccountRules.IsStrongPassword(password, profile.Email, profile.UserName))
        {
            return ServiceResult<T>.Invalid(AuthErrorCodes.WeakPassword, AuthMessages.WeakPassword);
        }

        if (await _accounts.EmailExistsAsync(profile.Email, cancellationToken))
        {
            return ServiceResult<T>.Conflict(AuthErrorCodes.EmailTaken, AuthMessages.EmailTaken);
        }

        if (await _accounts.UserNameExistsAsync(profile.UserName, cancellationToken))
        {
            return ServiceResult<T>.Conflict(AuthErrorCodes.UserNameTaken, AuthMessages.UserNameTaken);
        }

        return null;
    }

    private async Task<AppUser> NewUserAsync(
        AccountProfile profile, string password, string roleName, DateTime? emailVerifiedAt, CancellationToken cancellationToken)
    {
        // Roles are seeded (B4); a missing one is a broken deployment, not a user error.
        var role = await _accounts.FindRoleAsync(roleName, cancellationToken)
            ?? throw new InvalidOperationException($"Role '{roleName}' is not seeded.");

        var user = AppUserFactory.Create(profile, password, [role], _passwordHasher, emailVerifiedAt);
        _accounts.AddUser(user);
        return user;
    }

    /// <summary>Adds a hashed single-use token and returns the token itself, which only the email carries.</summary>
    private string NewAuthToken(AppUser user, AuthTokenPurpose purpose, TimeSpan lifetime)
    {
        var token = SecureToken.Create();
        _accounts.AddAuthToken(new AuthToken
        {
            UserId = user.Id,
            Purpose = purpose,
            TokenHash = SecureToken.Hash(token),
            ExpiresAt = _clock.UtcNow.Add(lifetime),
        });
        return token;
    }

    private async Task<AuthToken?> FindUsableTokenAsync(string token, AuthTokenPurpose purpose, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var stored = await _accounts.FindAuthTokenAsync(SecureToken.Hash(token), purpose, cancellationToken);
        return stored is { UsedAt: null, User.IsActive: true } && stored.ExpiresAt > _clock.UtcNow ? stored : null;
    }

    private Task<EmailMessage> ComposeLinkEmailAsync(
        string templateCode, AppUser user, string appUrl, string path, string token, CancellationToken cancellationToken)
    {
        var link = $"{appUrl.TrimEnd('/')}/{path}?token={Uri.EscapeDataString(token)}";
        return _emailComposer.ComposeAsync(
            templateCode,
            EmailComposer.DefaultLanguage,
            user.Email,
            new Dictionary<string, string>
            {
                [EmailMergeFields.DisplayName] = user.DisplayName,
                [EmailMergeFields.ActionLink] = link,
            },
            cancellationToken);
    }

    private async Task ActAsAsync(AppUser user, CancellationToken cancellationToken) =>
        _sessions.ActAs(user, AccountSessionFactory.RolesOf(user), await _accounts.GetScopeAsync(user.Id, cancellationToken));

    private static void RevokeAll(IEnumerable<RefreshToken> tokens, DateTime now)
    {
        foreach (var token in tokens)
        {
            token.RevokedAt = now;
        }
    }
}
