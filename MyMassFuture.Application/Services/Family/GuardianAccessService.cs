using System.Net.Mail;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.DTOs.Family;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Family;

/// <inheritdoc cref="IGuardianAccessService"/>
public sealed class GuardianAccessService : IGuardianAccessService
{
    private readonly IGuardianRepository _guardians;
    private readonly IClaimRepository _claims;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly AppLinkSettings _links;
    private readonly IStudentEmails _emails;
    private readonly IEmailComposer _composer;

    public GuardianAccessService(
        IGuardianRepository guardians, IClaimRepository claims, IUnitOfWork unitOfWork, ICurrentUser currentUser, IClock clock, IOptions<AppLinkSettings> links,
        IStudentEmails emails, IEmailComposer composer)
    {
        _emails = emails;
        _composer = composer;
        _guardians = guardians;
        _claims = claims;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
        _links = links.Value;
    }

    /// <summary>The page the guardian lands on; the token in it is the only secret.</summary>
    internal static string LinkFor(AppLinkSettings links, string token) => $"{links.PortalUrl.TrimEnd('/')}/family/open/{token}";

    internal static string Name(Guardian? guardian, string fallback) =>
        guardian is null ? fallback : $"{guardian.FirstName} {guardian.LastName}".Trim();

    public async Task<ServiceResult<IReadOnlyList<GuardianAccessDto>>> ListAsync(CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<IReadOnlyList<GuardianAccessDto>>.Forbidden();
        var list = await _guardians.ListAsync(studentId, cancellationToken);
        return ServiceResult<IReadOnlyList<GuardianAccessDto>>.Ok(list.Select(ToDto).ToList());
    }

    public async Task<ServiceResult<GuardianAccessDto>> InviteAsync(InviteGuardianRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (ReadOnly() is { } blocked) return ServiceResult<GuardianAccessDto>.Forbidden(blocked.Message, blocked.ErrorCode);
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<GuardianAccessDto>.Forbidden();

        var first = request.FirstName?.Trim() ?? string.Empty;
        var last = request.LastName?.Trim() ?? string.Empty;
        var email = request.InviteEmail?.Trim() ?? string.Empty;
        var errors = ValidateGuardian(first, last, email, request.RelationshipCode);
        if (errors.Count > 0) return ServiceResult<GuardianAccessDto>.ValidationFailed(errors, "Check the fields marked below.");
        if (await _guardians.HasLiveInviteAsync(studentId, email, cancellationToken))
        {
            return ServiceResult<GuardianAccessDto>.Conflict(ErrorCodes.GuardianInviteExists, "You already invited this email address. Use Resend to get a new link.");
        }

        var settings = await _claims.GetSettingsAsync(cancellationToken);
        var now = _clock.UtcNow;
        var token = SecureToken.Create();
        var guardian = new Guardian { FirstName = first, LastName = last, Email = email };
        var access = new GuardianAccess
        {
            StudentId = studentId, Guardian = guardian, InviteEmail = email, RelationshipCode = request.RelationshipCode.Trim(),
            Status = GuardianAccessStatus.Invited,
            CanSeeOffers = request.CanSeeOffers, CanSeeClaimStatus = request.CanSeeClaimStatus, CanGetReminders = request.CanGetReminders,
            InviteTokenHash = SecureToken.Hash(token), InvitedAt = now, ExpiresAt = now.AddDays(settings.InviteExpiryDays),
        };
        _guardians.AddGuardian(guardian);
        _guardians.AddAccess(access);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await SendInviteAsync(access, token, cancellationToken);
        return ServiceResult<GuardianAccessDto>.Ok(ToDto(access));
    }

    public async Task<ServiceResult<GuardianAccessDto>> UpdateAsync(Guid id, UpdateGuardianPermissionsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (ReadOnly() is { } blocked) return ServiceResult<GuardianAccessDto>.Forbidden(blocked.Message, blocked.ErrorCode);
        var access = await FindAsync(id, cancellationToken);
        if (access is null) return NotFound();
        if (access.Status == GuardianAccessStatus.Revoked) return ServiceResult<GuardianAccessDto>.Conflict(ErrorCodes.GuardianNotAvailable, "This person no longer has access.");

        access.CanSeeOffers = request.CanSeeOffers;
        access.CanSeeClaimStatus = request.CanSeeClaimStatus;
        access.CanGetReminders = request.CanGetReminders;
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<GuardianAccessDto>.Ok(ToDto(access));
    }

    public async Task<ServiceResult<GuardianAccessDto>> ResendAsync(Guid id, CancellationToken cancellationToken)
    {
        if (ReadOnly() is { } blocked) return ServiceResult<GuardianAccessDto>.Forbidden(blocked.Message, blocked.ErrorCode);
        var access = await FindAsync(id, cancellationToken);
        if (access is null) return NotFound();
        if (access.Status == GuardianAccessStatus.Revoked) return ServiceResult<GuardianAccessDto>.Conflict(ErrorCodes.GuardianNotAvailable, "This person no longer has access. Invite them again.");

        var settings = await _claims.GetSettingsAsync(cancellationToken);
        var token = SecureToken.Create();
        access.InviteTokenHash = SecureToken.Hash(token);
        access.InvitedAt = _clock.UtcNow;
        access.ExpiresAt = _clock.UtcNow.AddDays(settings.InviteExpiryDays);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await SendInviteAsync(access, token, cancellationToken);
        return ServiceResult<GuardianAccessDto>.Ok(ToDto(access));
    }

    public async Task<ServiceResult<GuardianAccessDto>> RevokeAsync(Guid id, CancellationToken cancellationToken)
    {
        if (ReadOnly() is { } blocked) return ServiceResult<GuardianAccessDto>.Forbidden(blocked.Message, blocked.ErrorCode);
        var access = await FindAsync(id, cancellationToken);
        if (access is null) return NotFound();
        if (access.Status != GuardianAccessStatus.Revoked)
        {
            access.Status = GuardianAccessStatus.Revoked;
            access.RevokedAt = _clock.UtcNow;

            // Any question waiting on this person is closed with the access.
            foreach (var claim in await OpenClaimIdsAsync(access.StudentId, cancellationToken))
            {
                var open = await _guardians.FindRequestAsync(claim, access.Id, cancellationToken);
                if (open is { Status: ConsentRequestStatus.Requested }) open.Status = ConsentRequestStatus.Cancelled;
            }

            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return ServiceResult<GuardianAccessDto>.Ok(ToDto(access));
    }

    // ---------- consent requests (E22) ----------

    public async Task<ServiceResult<ConsentRequestDto>> AskConsentAsync(string claimNumber, AskConsentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (ReadOnly() is { } blocked) return ServiceResult<ConsentRequestDto>.Forbidden(blocked.Message, blocked.ErrorCode);
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<ConsentRequestDto>.Forbidden();

        var (ask, failure) = await LoadAskContextAsync(studentId, claimNumber, cancellationToken);
        if (ask is null) return failure!;

        var access = await FindAsync(request.GuardianAccessId, cancellationToken);
        if (access is null) return ServiceResult<ConsentRequestDto>.NotFound("We could not find that person.");
        if (access.Status == GuardianAccessStatus.Revoked || access.GuardianId is null)
        {
            return ServiceResult<ConsentRequestDto>.Conflict(ErrorCodes.GuardianNotAvailable, "This person no longer has access. Invite them again.");
        }

        return await RequestConsentAsync(ask, access, isNewAccess: false, cancellationToken);
    }

    public async Task<ServiceResult<ConsentRequestDto>> InviteAndAskConsentAsync(string claimNumber, InviteAndAskConsentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (ReadOnly() is { } blocked) return ServiceResult<ConsentRequestDto>.Forbidden(blocked.Message, blocked.ErrorCode);
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<ConsentRequestDto>.Forbidden();

        var first = request.FirstName?.Trim() ?? string.Empty;
        var last = request.LastName?.Trim() ?? string.Empty;
        var email = request.InviteEmail?.Trim() ?? string.Empty;
        var errors = ValidateGuardian(first, last, email, request.RelationshipCode);
        if (errors.Count > 0) return ServiceResult<ConsentRequestDto>.ValidationFailed(errors, "Check the fields marked below.");

        var (ask, failure) = await LoadAskContextAsync(studentId, claimNumber, cancellationToken);
        if (ask is null) return failure!;

        // The same person added twice (a double click, or an earlier invite) reuses their invitation.
        var existing = await _guardians.FindLiveByEmailAsync(studentId, email, cancellationToken);
        if (existing is not null) return await RequestConsentAsync(ask, existing, isNewAccess: false, cancellationToken);

        var now = _clock.UtcNow;
        var guardian = new Guardian { FirstName = first, LastName = last, Email = email };
        var access = new GuardianAccess
        {
            StudentId = studentId, Guardian = guardian, InviteEmail = email, RelationshipCode = request.RelationshipCode.Trim(),
            Status = GuardianAccessStatus.Invited,
            // They need to see the claim they are asked about, and reminders help them help; the student can change this in Family Access.
            CanSeeOffers = true, CanSeeClaimStatus = true, CanGetReminders = true,
            // The guardian gets in through the consent link in the combined email. This invite token is never sent: Resend makes a usable one.
            InviteTokenHash = SecureToken.Hash(SecureToken.Create()), InvitedAt = now, ExpiresAt = now.AddDays(ask.Settings.InviteExpiryDays),
        };
        _guardians.AddGuardian(guardian);
        _guardians.AddAccess(access);
        return await RequestConsentAsync(ask, access, isNewAccess: true, cancellationToken);
    }

    /// <summary>What every consent request needs: a draft claim of this student, who must have a guardian consent, and the wording to show.</summary>
    private sealed record AskContext(Claim Claim, Student Student, ProgramSetting Settings, ConsentTemplate Template);

    private async Task<(AskContext? Context, ServiceResult<ConsentRequestDto>? Failure)> LoadAskContextAsync(Guid studentId, string claimNumber, CancellationToken cancellationToken)
    {
        var claim = await _claims.FindAsync(studentId, claimNumber, cancellationToken);
        if (claim is null) return (null, ServiceResult<ConsentRequestDto>.NotFound("We could not find that claim."));
        if (claim.Status != ClaimStatus.Draft) return (null, ServiceResult<ConsentRequestDto>.Invalid(ErrorCodes.ClaimNotDraft, "This claim was already submitted, so it does not need consent."));

        var settings = await _claims.GetSettingsAsync(cancellationToken);
        var student = await _claims.FindStudentAsync(studentId, cancellationToken);
        if (student is null || !settings.GuardianConsentRequiredUnder18 || !StudentAge.IsUnder18(student.DateOfBirth, _clock.EasternToday))
        {
            return (null, ServiceResult<ConsentRequestDto>.Invalid(ErrorCodes.ConsentNotRequired, "You do not need a parent or guardian to consent."));
        }

        if (claim.Consents.Any(c => c.GrantedBy == ConsentParty.Guardian))
        {
            return (null, ServiceResult<ConsentRequestDto>.Conflict(ErrorCodes.ConsentAlreadyGiven, "A parent or guardian already gave consent for this claim."));
        }

        var template = await _guardians.GetPublishedConsentAsync(ConsentCodes.GuardianConsent, cancellationToken);
        return template is null
            ? (null, ServiceResult<ConsentRequestDto>.NotFound("The consent wording is not set up yet."))
            : (new AskContext(claim, student, settings, template), null);
    }

    /// <summary>
    /// Creates (or renews) the request, saves it with the guardian when it is new, and emails one message. A guardian who has not
    /// opened an invitation yet gets the combined email (register, then give consent); everyone else gets the consent email.
    /// </summary>
    private async Task<ServiceResult<ConsentRequestDto>> RequestConsentAsync(AskContext ask, GuardianAccess access, bool isNewAccess, CancellationToken cancellationToken)
    {
        var (claim, student, settings, template) = ask;
        var now = _clock.UtcNow;
        var token = SecureToken.Create();
        var expires = now.AddDays(settings.InviteExpiryDays);
        var existing = isNewAccess ? null : await _guardians.FindRequestAsync(claim.Id, access.Id, cancellationToken);
        ConsentRequest consent;
        if (existing is { Status: ConsentRequestStatus.Requested })
        {
            // Asking again renews the link; the old one stops working.
            consent = existing;
            consent.TokenHash = SecureToken.Hash(token);
            consent.RequestedAt = now;
            consent.ExpiresAt = expires;
        }
        else
        {
            consent = new ConsentRequest
            {
                ClaimId = claim.Id, GuardianAccess = access, ConsentTemplateId = template.Id, TemplateVersion = template.Version,
                Status = ConsentRequestStatus.Requested, TokenHash = SecureToken.Hash(token), RequestedAt = now, ExpiresAt = expires,
            };
            _guardians.AddRequest(consent);
        }

        // The family session passes the access check, so the access outlives the request.
        if (access.ExpiresAt is null || access.ExpiresAt < expires) access.ExpiresAt = expires;
        _guardians.AddNotification(new Notification
        {
            StudentId = student.Id, Type = NotificationType.Claim, Channel = NotificationChannel.InApp,
            Title = "You asked for consent", Body = $"We asked {Name(access.Guardian, access.InviteEmail)} to give consent for claim {claim.ClaimNumber}.",
            LinkUrl = $"/portal/claim/{claim.ClaimNumber}/review", Status = NotificationStatus.Sent, SentAt = now,
        });
        // One save: the guardian, the invitation and the request exist together or not at all.
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        var combined = access.Status == GuardianAccessStatus.Invited;
        await _emails.SendAsync(async ct =>
        {
            var fields = new Dictionary<string, string>
            {
                [EmailMergeFields.PreferredName] = student.PreferredName ?? student.FirstName,
                [EmailMergeFields.Institution] = claim.Institution.Name,
                [EmailMergeFields.PortalLink] = LinkFor(_links, token),
            };
            var code = combined ? EmailTemplateCodes.GuardianInviteConsent : EmailTemplateCodes.GuardianConsent;
            var message = await _composer.ComposeAsync(code, EmailComposer.DefaultLanguage, access.InviteEmail, fields, ct);
            return message with { StudentId = student.Id };
        }, cancellationToken);
        return ServiceResult<ConsentRequestDto>.Ok(ToRequestDto(consent, claim.ClaimNumber));
    }

    public async Task<ServiceResult<IReadOnlyList<ConsentRequestDto>>> ListConsentRequestsAsync(string claimNumber, CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<IReadOnlyList<ConsentRequestDto>>.Forbidden();
        var claim = await _claims.FindAsync(studentId, claimNumber, cancellationToken);
        if (claim is null) return ServiceResult<IReadOnlyList<ConsentRequestDto>>.NotFound("We could not find that claim.");
        var requests = await _guardians.ListRequestsForClaimAsync(claim.Id, cancellationToken);
        return ServiceResult<IReadOnlyList<ConsentRequestDto>>.Ok(requests.Select(r => ToRequestDto(r, claim.ClaimNumber)).ToList());
    }

    public async Task<ServiceResult<ConsentRequestDto>> CancelConsentRequestAsync(string claimNumber, Guid requestId, CancellationToken cancellationToken)
    {
        if (ReadOnly() is { } blocked) return ServiceResult<ConsentRequestDto>.Forbidden(blocked.Message, blocked.ErrorCode);
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<ConsentRequestDto>.Forbidden();
        var claim = await _claims.FindAsync(studentId, claimNumber, cancellationToken);
        if (claim is null) return ServiceResult<ConsentRequestDto>.NotFound("We could not find that claim.");
        var requests = await _guardians.ListRequestsForClaimAsync(claim.Id, cancellationToken);
        var request = requests.FirstOrDefault(r => r.Id == requestId);
        if (request is null) return ServiceResult<ConsentRequestDto>.NotFound("We could not find that request.");
        if (request.Status != ConsentRequestStatus.Requested) return ServiceResult<ConsentRequestDto>.Conflict(ErrorCodes.ConsentClosed, "That request is already closed.");

        request.Status = ConsentRequestStatus.Cancelled;
        request.RespondedAt = _clock.UtcNow;
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<ConsentRequestDto>.Ok(ToRequestDto(request, claim.ClaimNumber));
    }

    // ---------- helpers ----------

    private Task SendInviteAsync(GuardianAccess access, string token, CancellationToken cancellationToken) =>
        _emails.SendAsync(async ct =>
        {
            var student = await _claims.FindStudentAsync(access.StudentId, ct) ?? throw new InvalidOperationException("The student of an invite must exist.");
            var fields = new Dictionary<string, string>
            {
                [EmailMergeFields.PreferredName] = student.PreferredName ?? student.FirstName,
                [EmailMergeFields.PortalLink] = LinkFor(_links, token),
            };
            var message = await _composer.ComposeAsync(EmailTemplateCodes.GuardianInvite, EmailComposer.DefaultLanguage, access.InviteEmail, fields, ct);
            return message with { StudentId = access.StudentId };
        }, cancellationToken);

    private Task<GuardianAccess?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        _currentUser.StudentId is { } studentId ? _guardians.FindForStudentAsync(studentId, id, cancellationToken) : Task.FromResult<GuardianAccess?>(null);

    private async Task<List<Guid>> OpenClaimIdsAsync(Guid studentId, CancellationToken cancellationToken)
    {
        var current = await _claims.GetCurrentAsync(studentId, cancellationToken);
        return current is null ? [] : [current.Id];
    }

    private (string Message, string ErrorCode)? ReadOnly() =>
        _currentUser.IsPreview ? ("Preview is read only.", ErrorCodes.PreviewReadOnly) : null;

    private static ServiceResult<GuardianAccessDto> NotFound() => ServiceResult<GuardianAccessDto>.NotFound("We could not find that person.");

    private static Dictionary<string, string[]> ValidateGuardian(string first, string last, string email, string? relationshipCode)
    {
        var errors = new Dictionary<string, string[]>();
        if (first.Length is 0 or > 60) errors["firstName"] = ["Enter their first name."];
        if (last.Length is 0 or > 60) errors["lastName"] = ["Enter their last name."];
        if (!IsEmail(email)) errors["inviteEmail"] = ["Enter a valid email address."];
        if (string.IsNullOrWhiteSpace(relationshipCode) || relationshipCode.Length > 40) errors["relationshipCode"] = ["Choose how they are related to you."];
        return errors;
    }

    private static bool IsEmail(string value) =>
        value.Length is > 3 and <= 150 && MailAddress.TryCreate(value, out var address) && address.Address == value && value.Contains('.', StringComparison.Ordinal);

    /// <summary>A link that ran out reads as Expired; the stored status is left alone.</summary>
    internal GuardianAccessStatus Shown(GuardianAccess access) =>
        access.Status is GuardianAccessStatus.Invited or GuardianAccessStatus.Active && access.ExpiresAt is { } expires && expires < _clock.UtcNow
            ? GuardianAccessStatus.Expired
            : access.Status;

    private GuardianAccessDto ToDto(GuardianAccess a) => new(
        a.Id, a.InviteEmail, a.Guardian is null ? null : Name(a.Guardian, a.InviteEmail), a.RelationshipCode, Shown(a),
        a.CanSeeOffers, a.CanSeeClaimStatus, a.CanGetReminders, a.InvitedAt, a.ExpiresAt, a.LastOpenedAt);

    private ConsentRequestDto ToRequestDto(ConsentRequest r, string claimNumber) => new(
        r.Id, claimNumber, r.GuardianAccessId, Name(r.GuardianAccess?.Guardian, r.GuardianAccess?.InviteEmail ?? string.Empty),
        r.Status == ConsentRequestStatus.Requested && r.ExpiresAt < _clock.UtcNow ? ConsentRequestStatus.Expired : r.Status,
        r.RequestedAt, r.ExpiresAt, r.RespondedAt);
}
