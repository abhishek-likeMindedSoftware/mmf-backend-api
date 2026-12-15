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
    private const int ReasonMax = 40;

    public async Task<ServiceResult<ClaimDto>> SubmitAsync(string claimNumber, CancellationToken cancellationToken)
    {
        if (StudentId() is not { } studentId) return ServiceResult<ClaimDto>.Forbidden();
        if (ReadOnly() is { } blocked) return ServiceResult<ClaimDto>.Forbidden(blocked.Message, blocked.ErrorCode);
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
            await _unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);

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
        var fields = new Dictionary<string, string>
        {
            [EmailMergeFields.PreferredName] = student.PreferredName ?? student.FirstName,
            [EmailMergeFields.Institution] = claim.Institution.Name,
            [EmailMergeFields.Program] = claim.Program?.Name ?? "Undecided",
            [EmailMergeFields.ClaimNumber] = claim.ClaimNumber,
            [EmailMergeFields.PortalLink] = $"{_links.PortalUrl.TrimEnd('/')}/portal/claim/{claim.ClaimNumber}/confirmation",
            [EmailMergeFields.Deadline] = claim.Term.ClaimDeadlineAt.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture),
        };
        var message = await _composer.ComposeAsync(
            EmailTemplateCodes.ClaimConfirmation, student.PreferredLanguage, claim.ContactEmail ?? student.Email ?? string.Empty, fields, cancellationToken);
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
            $"Program: {claim.Program?.Name ?? "Not sure yet"}",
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
        if (ReadOnly() is { } blocked) return ServiceResult<ClaimDto>.Forbidden(blocked.Message, blocked.ErrorCode);
        if (ReasonProblem(request.ReasonCode) is { } problem) return problem;
        var claim = await _claims.FindAsync(studentId, claimNumber, cancellationToken);
        if (claim is null) return ClaimNotFound<ClaimDto>();
        if (EnsureWithdrawable(claim) is { } refused) return refused;

        var now = _clock.UtcNow;
        Withdraw(claim, request.ReasonCode.Trim(), changing: false, now);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<ClaimDto>.Ok(await ToDtoAsync(claim, studentId, cancellationToken));
    }

    public async Task<ServiceResult<ClaimDto>> ChangeSelectionAsync(string claimNumber, ChangeSelectionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (StudentId() is not { } studentId) return ServiceResult<ClaimDto>.Forbidden();
        if (ReadOnly() is { } blocked) return ServiceResult<ClaimDto>.Forbidden(blocked.Message, blocked.ErrorCode);
        if (ReasonProblem(request.ReasonCode) is { } problem) return problem;
        var claim = await _claims.FindAsync(studentId, claimNumber, cancellationToken);
        if (claim is null) return ClaimNotFound<ClaimDto>();

        var settings = await _claims.GetSettingsAsync(cancellationToken);
        if (!settings.AllowChangeSelection) return ServiceResult<ClaimDto>.Invalid(ErrorCodes.ClaimChangeNotAllowed, "Changing your selection is not available right now.");
        if (EnsureWithdrawable(claim) is { } refused) return refused;

        var target = await _claims.FindOfferAsync(studentId, request.NewOfferSlug ?? string.Empty, cancellationToken);
        if (target is null) return ServiceResult<ClaimDto>.NotFound("We could not find that offer.", ErrorCodes.OfferNotFound);
        var now = _clock.UtcNow;

        // The new college must be claimable once this claim is gone, so it is judged as if the student had no active claim.
        var can = ClaimRules.Claimability(target, target.Term, null, now);
        if (target.Id == claim.OfferId || target.OfferType != OfferType.DirectAdmission || !can.CanClaim)
        {
            return ServiceResult<ClaimDto>.Invalid(ErrorCodes.OfferNotClaimable, can.ReasonText ?? "You cannot claim that offer.");
        }

        var student = await _claims.FindStudentAsync(studentId, cancellationToken);
        if (student is null) return ServiceResult<ClaimDto>.Forbidden();
        var form = await _forms.ResolveAsync(target.InstitutionId, cancellationToken);

        Claim? created = null;
        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // The withdrawn claim leaves the "one open claim" rule before the new draft is added.
            Withdraw(claim, request.ReasonCode.Trim(), changing: true, now);
            await _unitOfWork.SaveChangesAsync(ct);
            created = await AddDraftAsync(target, student, settings, form, ct);
            await _unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);

        return await GetAsync(created!.ClaimNumber, cancellationToken);
    }

    // ---------- helpers ----------

    /// <summary>Only a submitted claim can be withdrawn, and only until the change-selection deadline.</summary>
    private ServiceResult<ClaimDto>? EnsureWithdrawable(Claim claim)
    {
        if (!ClaimTracker.IsActive(claim)) return ServiceResult<ClaimDto>.Invalid(ErrorCodes.ClaimNotWithdrawable, "This claim cannot be withdrawn.");
        var deadline = claim.Term.ChangeSelectionDeadlineAt ?? claim.Term.ClaimDeadlineAt;
        return _clock.UtcNow > deadline
            ? ServiceResult<ClaimDto>.Invalid(ErrorCodes.ClaimChangeDeadlinePassed, "The deadline to change your selection has passed.")
            : null;
    }

    private static ServiceResult<ClaimDto>? ReasonProblem(string? reasonCode) =>
        string.IsNullOrWhiteSpace(reasonCode) || reasonCode.Trim().Length > ReasonMax
            ? Failure("reasonCode", "Choose a reason.")
            : null;

    private void Withdraw(Claim claim, string reasonCode, bool changing, DateTime now)
    {
        var college = claim.Institution.ShortName;
        claim.Status = ClaimStatus.Withdrawn;
        claim.WithdrawnAt = now;
        claim.WithdrawReasonCode = reasonCode;
        claim.WithdrawnBy = _currentUser.ActorId;
        claim.LastSavedAt = now;
        claim.Offer.Status = ClaimRules.WindowOpen(claim.Term, now) ? OfferStatus.Available : OfferStatus.Expired;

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
