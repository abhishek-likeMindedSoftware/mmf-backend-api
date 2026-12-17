using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Claims;
using MyMassFuture.Application.Services.Offers;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Family;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Family;

/// <inheritdoc cref="IFamilyService"/>
public sealed class FamilyService : IFamilyService
{
    private readonly IGuardianRepository _guardians;
    private readonly IClaimRepository _claims;
    private readonly IOfferRepository _offers;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public FamilyService(
        IGuardianRepository guardians, IClaimRepository claims, IOfferRepository offers, IUnitOfWork unitOfWork, ICurrentUser currentUser, IClock clock)
    {
        _guardians = guardians;
        _claims = claims;
        _offers = offers;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
    }

    // ---------- opening the link ----------

    public async Task<ServiceResult<FamilyOpenResult>> OpenAsync(string? token, CancellationToken cancellationToken)
    {
        // One answer for every kind of bad link, so a probe learns nothing.
        var invalid = ServiceResult<FamilyOpenResult>.NotFound("This link is not valid any more. Ask your student for a new one.", ErrorCodes.FamilyLinkInvalid);
        if (string.IsNullOrWhiteSpace(token) || token.Length > 100) return invalid;

        var hash = SecureToken.Hash(token.Trim());
        var now = _clock.UtcNow;
        var access = await _guardians.FindByTokenHashAsync(hash, cancellationToken);
        ConsentRequest? request = null;
        if (access is null)
        {
            request = await _guardians.FindRequestByTokenHashAsync(hash, cancellationToken);
            access = request?.GuardianAccess;
            if (request is { Status: ConsentRequestStatus.Cancelled } || request is not null && request.ExpiresAt < now) return invalid;
        }

        if (access is null || access.GuardianId is null || !IsLive(access, now)) return invalid;

        var justRegistered = access.Status == GuardianAccessStatus.Invited;
        if (justRegistered)
        {
            access.Status = GuardianAccessStatus.Active;
            access.AcceptedAt = now;
        }

        access.LastOpenedAt = now;
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<FamilyOpenResult>.Ok(new FamilyOpenResult(
            Session(access, request?.Claim.ClaimNumber, justRegistered), access.Id, access.GuardianId.Value, access.StudentId));
    }

    // ---------- the session's own requests ----------

    public async Task<ServiceResult<FamilySessionDto>> MeAsync(CancellationToken cancellationToken)
    {
        var (access, failure) = await RequireAccessAsync(cancellationToken);
        return access is null ? ServiceResult<FamilySessionDto>.Forbidden(failure!.Value.Message, failure.Value.Code) : ServiceResult<FamilySessionDto>.Ok(Session(access, null));
    }

    public async Task<ServiceResult<IReadOnlyList<FamilyStudentDto>>> StudentsAsync(CancellationToken cancellationToken)
    {
        var (access, failure) = await RequireAccessAsync(cancellationToken);
        return access is null
            ? ServiceResult<IReadOnlyList<FamilyStudentDto>>.Forbidden(failure!.Value.Message, failure.Value.Code)
            : ServiceResult<IReadOnlyList<FamilyStudentDto>>.Ok([ToStudent(access)]);
    }

    public async Task<ServiceResult<FamilyPlanDto>> PlanAsync(Guid studentId, CancellationToken cancellationToken)
    {
        var (access, failure) = await RequireAccessAsync(cancellationToken);
        if (access is null) return ServiceResult<FamilyPlanDto>.Forbidden(failure!.Value.Message, failure.Value.Code);
        if (access.StudentId != studentId) return ServiceResult<FamilyPlanDto>.NotFound("We could not find that student.");

        var term = await _offers.GetCurrentTermAsync(cancellationToken);
        if (term is null) return ServiceResult<FamilyPlanDto>.NotFound("The term is not set up yet.");

        // What the student shared, and nothing else: each part is null when its permission is off.
        var offers = access.CanSeeOffers
            ? (await _offers.GetStudentOffersAsync(studentId, cancellationToken)).Select(o => OfferService.Card(o, false)).ToList()
            : null;
        var claim = await _claims.GetCurrentAsync(studentId, cancellationToken);

        // The consent the guardian is being asked for is always theirs to see, even with the claim status hidden.
        var requests = (await _guardians.ListRequestsForStudentAsync(studentId, cancellationToken))
            .Where(r => r.GuardianAccessId == access.Id && r.Status is ConsentRequestStatus.Requested or ConsentRequestStatus.Granted)
            .Where(r => r.Status == ConsentRequestStatus.Granted || r.ExpiresAt >= _clock.UtcNow)
            .Select(r => new FamilyConsentRequestDto(r.Claim.ClaimNumber, r.Claim.Institution.ShortName, r.Status == ConsentRequestStatus.Granted ? "Given" : "Requested"))
            .DistinctBy(r => r.ClaimNumber).ToList();

        // The college the student has claimed, or is claiming (a draft). A guardian who was asked to consent always sees the claim they were asked about.
        var showClaim = claim is not null && (access.CanSeeClaimStatus || requests.Any(r => r.ClaimNumber == claim.ClaimNumber && r.Status == "Requested"));
        var showTracker = showClaim && access.CanSeeClaimStatus && claim!.Status != ClaimStatus.Draft;

        var daysLeft = Math.Max(0, term.ClaimDeadlineAt.Date.Subtract(_clock.UtcNow.Date).Days);
        return ServiceResult<FamilyPlanDto>.Ok(new FamilyPlanDto(
            ToStudent(access), OfferService.ToDto(term), daysLeft, offers,
            showClaim ? new FamilyClaimSummaryDto(claim!.ClaimNumber, claim.Status, claim.Institution.ShortName, claim.Institution.Slug, claim.CurrentStep, claim.LastSavedAt, claim.SubmittedAt) : null,
            showTracker ? ClaimTracker.For(claim!) : null,
            requests));
    }

    // ---------- consent ----------

    public async Task<ServiceResult<FamilyConsentDto>> GetConsentAsync(string claimNumber, CancellationToken cancellationToken)
    {
        var (access, failure) = await RequireAccessAsync(cancellationToken);
        if (access is null) return ServiceResult<FamilyConsentDto>.Forbidden(failure!.Value.Message, failure.Value.Code);
        var found = await FindRequestAsync(access, claimNumber, cancellationToken);
        return found is null ? NotFoundConsent() : ServiceResult<FamilyConsentDto>.Ok(ToConsent(found.Value.Claim, found.Value.Request, access));
    }

    public async Task<ServiceResult<FamilyConsentDto>> GrantAsync(string claimNumber, GiveConsentRequest request, string? userAgent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (access, failure) = await RequireAccessAsync(cancellationToken);
        if (access is null) return ServiceResult<FamilyConsentDto>.Forbidden(failure!.Value.Message, failure.Value.Code);
        var found = await FindRequestAsync(access, claimNumber, cancellationToken);
        if (found is null) return NotFoundConsent();
        var (claim, consent) = found.Value;

        var open = Open(claim, consent);
        if (open is not null) return open;
        if (!request.Agree) return ServiceResult<FamilyConsentDto>.ValidationFailed(new Dictionary<string, string[]> { ["agree"] = ["Tick the box to agree."] }, "Tick the box to agree.");
        var typed = request.TypedName?.Trim() ?? string.Empty;
        if (typed.Length is < 2 or > 120)
        {
            return ServiceResult<FamilyConsentDto>.ValidationFailed(new Dictionary<string, string[]> { ["typedName"] = ["Type your full name to sign."] }, "Type your full name to sign.");
        }

        // The wording they agree to is the wording they were shown: code and version must match the request.
        if (!string.Equals(request.Code, consent.ConsentTemplate.Code, StringComparison.Ordinal) || request.Version != consent.TemplateVersion)
        {
            return ServiceResult<FamilyConsentDto>.Conflict(ErrorCodes.ConsentClosed, "The wording changed. Open the link again to read the latest version.");
        }

        var now = _clock.UtcNow;
        consent.Status = ConsentRequestStatus.Granted;
        consent.RespondedAt = now;
        consent.TypedName = typed;
        consent.IpAddress = Trim(_currentUser.IpAddress, 64);
        consent.UserAgent = Trim(userAgent, 300);
        _guardians.AddConsent(new ClaimConsent
        {
            ClaimId = claim.Id, ConsentTemplateId = consent.ConsentTemplateId, TemplateVersion = consent.TemplateVersion,
            GrantedBy = ConsentParty.Guardian, GuardianId = access.GuardianId, GrantedAt = now,
        });
        var who = GuardianAccessService.Name(access.Guardian, "Your parent or guardian");
        AddEvent(claim, ClaimEventType.GuardianConsented, $"{who} gave consent for your claim to {claim.Institution.ShortName}.", now);
        AddNotification(claim, "Your guardian gave consent", $"{who} agreed. You can now send your claim.", $"/portal/claim/{claim.ClaimNumber}/review", now);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<FamilyConsentDto>.Ok(ToConsent(claim, consent, access));
    }

    public async Task<ServiceResult<FamilyConsentDto>> DeclineAsync(string claimNumber, DeclineConsentRequest request, string? userAgent, CancellationToken cancellationToken)
    {
        var (access, failure) = await RequireAccessAsync(cancellationToken);
        if (access is null) return ServiceResult<FamilyConsentDto>.Forbidden(failure!.Value.Message, failure.Value.Code);
        var found = await FindRequestAsync(access, claimNumber, cancellationToken);
        if (found is null) return NotFoundConsent();
        var (claim, consent) = found.Value;

        var open = Open(claim, consent);
        if (open is not null) return open;

        var now = _clock.UtcNow;
        consent.Status = ConsentRequestStatus.Declined;
        consent.RespondedAt = now;
        consent.IpAddress = Trim(_currentUser.IpAddress, 64);
        consent.UserAgent = Trim(userAgent, 300);
        var who = GuardianAccessService.Name(access.Guardian, "Your parent or guardian");
        AddEvent(claim, ClaimEventType.GuardianDeclined, $"{who} did not give consent for your claim to {claim.Institution.ShortName}.", now);
        AddNotification(claim, "Your guardian did not give consent", $"{who} said no for now. Talk with them, then ask again.", $"/portal/claim/{claim.ClaimNumber}/review", now);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<FamilyConsentDto>.Ok(ToConsent(claim, consent, access));
    }

    // ---------- helpers ----------

    /// <summary>The invitation behind this session, still live. Checked on every request.</summary>
    private async Task<(GuardianAccess? Access, (string Message, string Code)? Failure)> RequireAccessAsync(CancellationToken cancellationToken)
    {
        var ended = ("This link is no longer valid. Ask your student for a new one.", ErrorCodes.FamilyAccessEnded);
        if (_currentUser.GuardianAccessId is not { } id) return (null, ended);
        var access = await _guardians.FindAsync(id, cancellationToken);
        return access is not null && access.GuardianId is not null && IsLive(access, _clock.UtcNow) && access.GuardianId == _currentUser.GuardianId
            ? (access, null)
            : (null, ended);
    }

    private static bool IsLive(GuardianAccess access, DateTime now) =>
        access.Status is GuardianAccessStatus.Invited or GuardianAccessStatus.Active && access.ExpiresAt is { } expires && expires >= now;

    private async Task<(Claim Claim, ConsentRequest Request)?> FindRequestAsync(GuardianAccess access, string claimNumber, CancellationToken cancellationToken)
    {
        var claim = await _claims.FindAsync(access.StudentId, claimNumber, cancellationToken);
        if (claim is null) return null;
        var request = await _guardians.FindRequestAsync(claim.Id, access.Id, cancellationToken);
        return request is null ? null : (claim, request);
    }

    /// <summary>A failure when the request can no longer be answered; null while it is open.</summary>
    private ServiceResult<FamilyConsentDto>? Open(Claim claim, ConsentRequest consent)
    {
        if (consent.Status != ConsentRequestStatus.Requested || consent.ExpiresAt < _clock.UtcNow)
        {
            return ServiceResult<FamilyConsentDto>.Conflict(ErrorCodes.ConsentClosed, "This request is closed. Ask your student to send a new one.");
        }

        return claim.Status == ClaimStatus.Draft
            ? null
            : ServiceResult<FamilyConsentDto>.Conflict(ErrorCodes.ConsentClosed, "This claim does not need consent any more.");
    }

    private static ServiceResult<FamilyConsentDto> NotFoundConsent() => ServiceResult<FamilyConsentDto>.NotFound("We could not find that consent request.");

    private FamilyConsentDto ToConsent(Claim claim, ConsentRequest consent, GuardianAccess access)
    {
        var student = access.Student;
        var status = consent.Status == ConsentRequestStatus.Granted ? "Given" : consent.Status.ToString();
        if (consent.Status == ConsentRequestStatus.Requested && consent.ExpiresAt < _clock.UtcNow) status = "Expired";
        return new FamilyConsentDto(
            claim.ClaimNumber, $"{student.FirstName} {student.LastName}", claim.Institution.Name, claim.Program?.Name, claim.Term.Name,
            new FamilyConsentTextDto(consent.ConsentTemplate.Code, consent.TemplateVersion, consent.ConsentTemplate.Text.Replace("{{institution}}", claim.Institution.Name, StringComparison.Ordinal)),
            status, consent.Status == ConsentRequestStatus.Granted ? consent.RespondedAt : null);
    }

    private static FamilySessionDto Session(GuardianAccess access, string? consentClaimNumber, bool justRegistered = false) => new(
        access.StudentId, access.Student.PreferredName ?? access.Student.FirstName, GuardianAccessService.Name(access.Guardian, access.InviteEmail),
        access.RelationshipCode, consentClaimNumber, justRegistered);

    private static FamilyStudentDto ToStudent(GuardianAccess access) => new(
        access.StudentId, $"{access.Student.PreferredName ?? access.Student.FirstName} {access.Student.LastName}".Trim(),
        access.CanSeeOffers, access.CanSeeClaimStatus, access.CanGetReminders);

    private static string? Trim(string? value, int max) => value is null ? null : value.Length <= max ? value : value[..max];

    private void AddEvent(Claim claim, ClaimEventType type, string summary, DateTime now) =>
        _guardians.AddEvent(new ClaimEvent
        {
            StudentId = claim.StudentId, ClaimId = claim.Id, OfferId = claim.OfferId, EventType = type, Summary = summary, ActorType = ActorType.Guardian, OccurredAt = now,
        });

    private void AddNotification(Claim claim, string title, string body, string link, DateTime now) =>
        _guardians.AddNotification(new Notification
        {
            StudentId = claim.StudentId, Type = NotificationType.Claim, Channel = NotificationChannel.InApp, Title = title, Body = body, LinkUrl = link,
            Status = NotificationStatus.Sent, SentAt = now,
        });
}
