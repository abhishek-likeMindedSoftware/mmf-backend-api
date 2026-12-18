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
using MyMassFuture.Shared.DTOs.Students;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Auth;

/// <inheritdoc cref="IImpersonationService"/>
public sealed class ImpersonationService : IImpersonationService
{
    /// <summary>Audited on the student record when a staff user asks to impersonate.</summary>
    public const string AuditImpersonate = "Staff.Impersonate";

    /// <summary>The portal route that redeems the handoff code; the code travels in the URL fragment.</summary>
    public const string PortalRoute = "impersonate";

    private const string NotLinkedMessage = "This record is not linked to an account.";
    private const string UnavailableMessage = "The student's account is turned off or its email is not confirmed yet.";
    private const string CodeInvalidMessage = "This sign-in link has expired or was already used. Start again from the console.";

    private readonly IAccountRepository _accounts;
    private readonly IStudentRepository _students;
    private readonly IUnitOfWork _unitOfWork;
    private readonly AccountSessionFactory _sessions;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly IClock _clock;
    private readonly JwtSettings _jwt;
    private readonly AppLinkSettings _links;
    private readonly ILogger<ImpersonationService> _logger;

    public ImpersonationService(
        IAccountRepository accounts,
        IStudentRepository students,
        IUnitOfWork unitOfWork,
        AccountSessionFactory sessions,
        ICurrentUser currentUser,
        IAuditContext auditContext,
        IClock clock,
        IOptions<JwtSettings> jwtOptions,
        IOptions<AppLinkSettings> linkOptions,
        ILogger<ImpersonationService> logger)
    {
        _accounts = accounts;
        _students = students;
        _unitOfWork = unitOfWork;
        _sessions = sessions;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _clock = clock;
        _jwt = jwtOptions.Value;
        _links = linkOptions.Value;
        _logger = logger;
    }

    public async Task<ServiceResult<ImpersonationStartDto>> StartAsync(Guid studentId, CancellationToken cancellationToken)
    {
        if (!ConsoleCaller.IsStaff(_currentUser) || _currentUser.UserId is not { } staffUserId)
        {
            return ServiceResult<ImpersonationStartDto>.NotFound();
        }

        if (!ConsoleCaller.IsStaffOperator(_currentUser))
        {
            return ServiceResult<ImpersonationStartDto>.Forbidden();
        }

        var view = await _students.Get360Async(studentId, cancellationToken);
        if (view is null)
        {
            return ServiceResult<ImpersonationStartDto>.NotFound();
        }

        if (view.UserId is not { } studentUserId)
        {
            return ServiceResult<ImpersonationStartDto>.Conflict(LinkErrorCodes.StudentNotLinked, NotLinkedMessage);
        }

        var account = await _accounts.FindUserByIdAsync(studentUserId, cancellationToken);
        if (account is null || !ImpersonationRules.CanBeImpersonated(account))
        {
            return ServiceResult<ImpersonationStartDto>.Conflict(ErrorCodes.ImpersonationUnavailable, UnavailableMessage);
        }

        var code = SecureToken.Create();
        var expiresAt = _clock.UtcNow.AddSeconds(_jwt.ImpersonationHandoffSeconds);
        _accounts.AddAuthToken(new AuthToken
        {
            UserId = studentUserId,
            ActorUserId = staffUserId,
            Purpose = AuthTokenPurpose.ImpersonationHandoff,
            TokenHash = SecureToken.Hash(code),
            ExpiresAt = expiresAt,
        });
        _auditContext.AddAction(AuditImpersonate, nameof(Student), studentId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("{Actor} asked to impersonate student {StudentId}.", _currentUser.ActorId, studentId);

        // The fragment is never sent to a server, so the code stays out of request logs and Referer headers.
        var url = $"{_links.PortalUrl.TrimEnd('/')}/{PortalRoute}#code={Uri.EscapeDataString(code)}";
        return ServiceResult<ImpersonationStartDto>.Ok(new ImpersonationStartDto(url, expiresAt));
    }

    public async Task<ServiceResult<AuthSession<MeDto>>> RedeemAsync(ImpersonationRedeemRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Code) || request.Code.Length > AuthFieldLimits.Token)
        {
            return CodeInvalid();
        }

        var now = _clock.UtcNow;
        var handoff = await _accounts.FindAuthTokenAsync(SecureToken.Hash(request.Code), AuthTokenPurpose.ImpersonationHandoff, cancellationToken);
        if (handoff is not { UsedAt: null, ActorUserId: { } staffUserId } || handoff.ExpiresAt <= now)
        {
            return CodeInvalid();
        }

        // Spent on the first try, whatever the checks below say.
        handoff.UsedAt = now;

        var student = handoff.User;
        var staff = await _accounts.FindUserByIdAsync(staffUserId, cancellationToken);
        var scope = await _accounts.GetScopeAsync(student.Id, cancellationToken);
        if (staff is null
            || !ImpersonationRules.CanImpersonate(staff, now)
            || !ImpersonationRules.CanBeImpersonated(student)
            || scope.StudentId is null)
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            _logger.LogWarning("Impersonation handoff for account {UserId} by {StaffUserId} refused: the staff user or the account no longer qualifies.",
                student.Id, staffUserId);
            return CodeInvalid();
        }

        var impersonator = new Impersonator(staff.Id, staff.UserName, staff.DisplayName, now.AddMinutes(_jwt.ImpersonationMinutes));
        var tokens = await _sessions.IssueAsync(student, AppNames.Portal, Guid.NewGuid(), scope, impersonator, cancellationToken);
        _auditContext.AddAction(AuthAuditActions.ImpersonationStarted, nameof(AppUser), student.Id, newValue: impersonator.EndsAt.ToString("O"));
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Staff user {StaffUserId} is impersonating account {UserId} until {EndsAt:O}.", staff.Id, student.Id, impersonator.EndsAt);

        var session = await _sessions.CompleteAsync<MeDto>(student, AppNames.Portal, tokens, cancellationToken)
            ?? throw new InvalidOperationException($"Account {student.Id} could not be read back after impersonation started.");
        return ServiceResult<AuthSession<MeDto>>.Ok(session, "Signed in.");
    }

    private static ServiceResult<AuthSession<MeDto>> CodeInvalid() =>
        ServiceResult<AuthSession<MeDto>>.Invalid(AuthErrorCodes.TokenInvalid, CodeInvalidMessage);
}
