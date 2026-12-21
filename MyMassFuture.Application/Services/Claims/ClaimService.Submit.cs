using System.Globalization;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Claims;

// Submit, the confirmation page, withdraw and change selection (plan E18).
public sealed partial class ClaimService
{
    public const string NotSubmitted = "CLAIM_NOT_SUBMITTED";

    public async Task<ServiceResult<ClaimDto>> SubmitAsync(string claimNumber, CancellationToken cancellationToken)
    {
        if (StudentId() is not { } studentId) return ServiceResult<ClaimDto>.Forbidden();
        if (StudentOnly() is { } blocked) return ServiceResult<ClaimDto>.Forbidden(blocked.Message, blocked.ErrorCode);
        var claim = await _claims.FindAsync(studentId, claimNumber, cancellationToken);
        if (claim is null) return ClaimNotFound<ClaimDto>();
        if (claim.Status != ClaimStatus.Draft) return ServiceResult<ClaimDto>.Invalid(ErrorCodes.ClaimNotDraft, "This claim was already submitted.");

        // Every rule runs again here, whatever the review page said a minute ago.
        var ctx = await LoadContextAsync(claim, studentId, cancellationToken);
        var blockers = await BlockersAsync(claim, ctx, cancellationToken);
        if (blockers.Count > 0) return ServiceResult<ClaimDto>.Invalid(blockers[0].Code, blockers[0].Message, blockers);

        var settings = await _claims.GetSettingsAsync(cancellationToken);
        var now = _clock.UtcNow;
        var college = claim.Institution.ShortName;
        Delivery? queued = null;
        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            claim.Status = ClaimStatus.Submitted;
            claim.SubmittedAt = now;
            claim.LastSavedAt = now;
            claim.CurrentStep = Steps(claim, ctx).Count + 1;
            claim.RequiresGuardianConsent = NeedsGuardian(ctx.Student, settings);
            claim.Offer.Status = OfferStatus.Claimed;

            AddEvent(claim, ClaimEventType.ClaimSubmitted, $"You claimed your spot at {college}. Claim {claim.ClaimNumber}.", ActorType.Student, now);
            AddEvent(claim, ClaimEventType.DeliveryQueued, $"Your claim was queued to send to {college}.", ActorType.System, now);
            AddNotification(claim, $"You claimed your spot at {college}", $"Claim {claim.ClaimNumber} was submitted.", $"/portal/claim/{claim.ClaimNumber}/confirmation", now);
            // The enrollment intent record is queued with the claim (03-business-rules.md section 4.3, step 6).
            queued = await _deliveries.QueueAsync(claim, DeliveryAction.Claim, ct);
            await _unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);

        // No background worker yet (MASTER_PLAN.md D8): the record is sent as soon as the claim is saved.
        if (queued is not null) await _deliveries.SendAsync(queued.Id, resendReason: null, cancellationToken);

        // 03-business-rules.md section 4.3, step 8. A claim with no email address anywhere has nothing to send to.
        if (!string.IsNullOrWhiteSpace(ClaimConfirmationEmail.To(claim, ctx.Student)))
        {
            await _emails.SendAsync(ct => ClaimConfirmationEmail.ComposeAsync(_composer, claim, ctx.Student, _links.PortalUrl, ct), cancellationToken);
        }

        return ServiceResult<ClaimDto>.Ok(ToDto(claim, ctx));
    }

    public async Task<ServiceResult<ConfirmationDto>> GetConfirmationAsync(string claimNumber, CancellationToken cancellationToken)
    {
        if (StudentId() is not { } studentId) return ServiceResult<ConfirmationDto>.Forbidden();
        var claim = await _claims.FindAsync(studentId, claimNumber, cancellationToken);
        if (claim is null) return ClaimNotFound<ConfirmationDto>();
        if (claim.Status == ClaimStatus.Draft) return ServiceResult<ConfirmationDto>.Invalid(NotSubmitted, "This claim has not been submitted yet.");

        var ctx = await LoadContextAsync(claim, studentId, cancellationToken);
        var block = await _content.GetContentAsync(ContentBlockKeys.ClaimNextSteps, ctx.Student.PreferredLanguage, cancellationToken);
        if (!block.Success || block.Data is null) return ServiceResult<ConfirmationDto>.NotFound("We could not find the next steps.");

        var nextSteps = block.Data with { BodyMarkdown = block.Data.BodyMarkdown.Replace("{{institution}}", claim.Institution.ShortName, StringComparison.Ordinal) };
        var tracker = ClaimTracker.For(claim) ?? new TrackerDto(null, []);
        // Nothing is emailed in this version, so there is no "sent" time: the email can still be read here.
        return ServiceResult<ConfirmationDto>.Ok(new ConfirmationDto(ToDto(claim, ctx), nextSteps, tracker, null));
    }

    public async Task<ServiceResult<EmailPreviewDto>> GetEmailAsync(string claimNumber, CancellationToken cancellationToken)
    {
        if (StudentId() is not { } studentId) return ServiceResult<EmailPreviewDto>.Forbidden();
        var claim = await _claims.FindAsync(studentId, claimNumber, cancellationToken);
        if (claim is null) return ClaimNotFound<EmailPreviewDto>();
        if (claim.Status == ClaimStatus.Draft) return ServiceResult<EmailPreviewDto>.Invalid(NotSubmitted, "This claim has not been submitted yet.");

        var student = await _claims.FindStudentAsync(studentId, cancellationToken) ?? throw new InvalidOperationException("The student of a claim must exist.");
        var message = await ClaimConfirmationEmail.ComposeAsync(_composer, claim, student, _links.PortalUrl, cancellationToken);
        return ServiceResult<EmailPreviewDto>.Ok(new EmailPreviewDto(message.Subject, message.HtmlBody, claim.SubmittedAt ?? _clock.UtcNow));
    }

    public async Task<ServiceResult<ClaimFileDto>> GetReceiptAsync(string claimNumber, CancellationToken cancellationToken)
    {
        if (StudentId() is not { } studentId) return ServiceResult<ClaimFileDto>.Forbidden();
        var claim = await _claims.FindAsync(studentId, claimNumber, cancellationToken);
        if (claim is null) return ClaimNotFound<ClaimFileDto>();
        if (claim.Status == ClaimStatus.Draft) return ServiceResult<ClaimFileDto>.Invalid(NotSubmitted, "This claim has not been submitted yet.");

        var student = await _claims.FindStudentAsync(studentId, cancellationToken) ?? throw new InvalidOperationException("The student of a claim must exist.");
        var lines = new List<string>
        {
            $"Claim number: {claim.ClaimNumber}",
            $"College: {claim.Institution.Name}",
            $"Program: {ClaimPrograms.Names(claim) ?? "Not sure yet"}",
            $"Start term: {claim.Term.Name}",
            $"Student: {student.FirstName} {student.LastName}",
            $"Submitted: {claim.SubmittedAt?.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture) ?? "-"} (UTC)",
            $"Status: {claim.Status}",
            string.Empty,
            "Keep this page for your records. It is not a bill and costs nothing.",
        };
        return ServiceResult<ClaimFileDto>.Ok(new ClaimFileDto($"claim-receipt-{claim.ClaimNumber}.pdf", "application/pdf", ReceiptPdf.Create("MyMassFuture claim receipt", lines)));
    }

    public async Task<ServiceResult<ClaimDto>> WithdrawAsync(string claimNumber, WithdrawRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (StudentId() is not { } studentId) return ServiceResult<ClaimDto>.Forbidden();
        if (StudentOnly() is { } blocked) return ServiceResult<ClaimDto>.Forbidden(blocked.Message, blocked.ErrorCode);
        if (ReasonProblem(request.ReasonCode) is { } problem) return problem;
        var claim = await _claims.FindAsync(studentId, claimNumber, cancellationToken);
        if (claim is null) return ClaimNotFound<ClaimDto>();
        var settings = await _claims.GetSettingsAsync(cancellationToken);
        if (!settings.AllowWithdrawal) return ServiceResult<ClaimDto>.Invalid(ErrorCodes.ClaimWithdrawNotAllowed, "Withdrawing a claim is not available right now. Contact DHE for help.");
        if (EnsureWithdrawable(claim) is { } refused) return refused;

        var now = _clock.UtcNow;
        Withdraw(claim, request.ReasonCode.Trim(), changing: false, now);
        // The college is told with a withdrawal record (03-business-rules.md section 4.4), sent once it is saved.
        var queued = await _deliveries.QueueAsync(claim, DeliveryAction.Withdraw, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        if (queued is not null) await _deliveries.SendAsync(queued.Id, resendReason: null, cancellationToken);
        return ServiceResult<ClaimDto>.Ok(await ToDtoAsync(claim, studentId, cancellationToken));
    }

    public async Task<ServiceResult<ClaimDto>> ChangeSelectionAsync(string claimNumber, ChangeSelectionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (StudentId() is not { } studentId) return ServiceResult<ClaimDto>.Forbidden();
        if (StudentOnly() is { } blocked) return ServiceResult<ClaimDto>.Forbidden(blocked.Message, blocked.ErrorCode);
        if (ReasonProblem(request.ReasonCode) is { } problem) return problem;
        var claim = await _claims.FindAsync(studentId, claimNumber, cancellationToken);
        if (claim is null) return ClaimNotFound<ClaimDto>();

        var settings = await _claims.GetSettingsAsync(cancellationToken);
        if (!settings.AllowChangeSelection) return ServiceResult<ClaimDto>.Invalid(ErrorCodes.ClaimChangeNotAllowed, "Changing your selection is not available right now.");
        if (EnsureWithdrawable(claim) is { } refused) return refused;

        var target = await _claims.FindOfferAsync(studentId, request.NewOfferSlug ?? string.Empty, cancellationToken);
        if (target is null) return ServiceResult<ClaimDto>.NotFound("We could not find that offer.", ErrorCodes.OfferNotFound);
        var now = _clock.UtcNow;

        // The new college must be claimable once this claim is gone: it is judged against the student's other claims only, with no
        // limit, because a change swaps one claim for another and never adds one.
        var others = (await _claims.GetActiveClaimsAsync(studentId, cancellationToken)).Where(c => c.Id != claim.Id).ToList();
        var can = ClaimRules.Claimability(target, target.Term, others, maxActiveClaims: null, now);
        if (target.Id == claim.OfferId || target.OfferType != OfferType.DirectAdmission || !can.CanClaim)
        {
            return ServiceResult<ClaimDto>.Invalid(ErrorCodes.OfferNotClaimable, can.ReasonText ?? "You cannot claim that offer.");
        }

        // The change starts a draft at the new college, and a student has one claim in progress at a time.
        if (await _claims.GetDraftAsync(studentId, cancellationToken) is { } draft)
        {
            return ServiceResult<ClaimDto>.Conflict(
                ErrorCodes.ClaimDraftExists, $"You have a claim in progress for {draft.Institution.ShortName}. Finish or discard it before you change your selection.");
        }

        var student = await _claims.FindStudentAsync(studentId, cancellationToken);
        if (student is null) return ServiceResult<ClaimDto>.Forbidden();
        var form = await _forms.ResolveAsync(target.InstitutionId, cancellationToken);

        Claim? created = null;
        Delivery? queued = null;
        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // The withdrawn claim leaves the "one open claim per college" index before the new draft is added.
            Withdraw(claim, request.ReasonCode.Trim(), changing: true, now);
            queued = await _deliveries.QueueAsync(claim, DeliveryAction.Withdraw, ct);
            await _unitOfWork.SaveChangesAsync(ct);
            created = await AddDraftAsync(target, student, settings, form, ct);
            await _unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);

        if (queued is not null) await _deliveries.SendAsync(queued.Id, resendReason: null, cancellationToken);

        return await GetAsync(created!.ClaimNumber, cancellationToken);
    }

    // ---------- helpers ----------

    /// <summary>Only a submitted claim can be withdrawn, and only until the change-selection deadline.</summary>
    private ServiceResult<ClaimDto>? EnsureWithdrawable(Claim claim) =>
        ClaimWithdrawal.Refusal(claim, _clock.UtcNow) is { } refused ? ServiceResult<ClaimDto>.FailedFrom(refused) : null;

    private static ServiceResult<ClaimDto>? ReasonProblem(string? reasonCode) =>
        string.IsNullOrWhiteSpace(reasonCode) || reasonCode.Trim().Length > ClaimWithdrawal.ReasonCodeMax
            ? Failure("reasonCode", "Choose a reason.")
            : null;

    private void Withdraw(Claim claim, string reasonCode, bool changing, DateTime now)
    {
        var college = claim.Institution.ShortName;
        ClaimWithdrawal.Apply(claim, reasonCode, _currentUser.ActorId, now);

        AddEvent(claim, changing ? ClaimEventType.SelectionChanged : ClaimEventType.ClaimWithdrawn,
            changing ? $"You changed your selection from {college}." : $"You withdrew your claim for {college}.", ActorType.Student, now);
        AddNotification(claim, $"Claim {claim.ClaimNumber} withdrawn", $"{college} will be told.", "/portal/activity", now);
    }

    /// <summary>A new draft for an offer, with its Activity line. The caller saves.</summary>
    private async Task<Claim> AddDraftAsync(Offer offer, Student student, ProgramSetting settings, ClaimFormChoice? form, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var claim = new Claim
        {
            ClaimNumber = await _claims.NextClaimNumberAsync(offer.Term, cancellationToken),
            StudentId = student.Id, OfferId = offer.Id, InstitutionId = offer.InstitutionId, TermId = offer.TermId,
            Status = ClaimStatus.Draft, CurrentStep = 1, LastSavedAt = now,
            CommunicationLanguage = student.PreferredLanguage, ContactEmail = student.Email, ContactMobilePhone = student.MobilePhone, ContactSmsOptIn = student.SmsOptIn,
            RequiresGuardianConsent = NeedsGuardian(student, settings),
            ClaimFormTemplateId = form?.TemplateId, ClaimFormVersion = form?.Version,
        };
        _claims.Add(claim);
        AddEvent(claim, ClaimEventType.ClaimStarted, $"You started a claim for {offer.Institution.ShortName}.", ActorType.Student, now);
        return claim;
    }

    private void AddEvent(Claim claim, ClaimEventType type, string summary, ActorType actor, DateTime now) =>
        _claims.AddEvent(new ClaimEvent
        {
            StudentId = claim.StudentId, Claim = claim, OfferId = claim.OfferId, EventType = type, Summary = summary, ActorType = actor, OccurredAt = now,
        });

    private void AddNotification(Claim claim, string title, string body, string link, DateTime now) =>
        _claims.AddNotification(new Notification
        {
            StudentId = claim.StudentId, Type = NotificationType.Claim, Channel = NotificationChannel.InApp, Title = title, Body = body, LinkUrl = link,
            Status = NotificationStatus.Sent, SentAt = now,
        });
}
