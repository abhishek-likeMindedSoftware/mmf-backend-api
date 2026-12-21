using System.Net.Mail;
using Microsoft.Extensions.Options;
using System.Text.RegularExpressions;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Offers;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Claims;

/// <inheritdoc cref="IClaimService"/>
public sealed partial class ClaimService : IClaimService
{
    public const string StepIncomplete = "CLAIM_STEP_INCOMPLETE";
    public const string OfferUnavailable = "CLAIM_OFFER_UNAVAILABLE";
    public const string GuardianConsentRequired = "CLAIM_GUARDIAN_CONSENT_REQUIRED";
    public const string NoGuardian = "CLAIM_NO_GUARDIAN";

    private const int PhoneMin = 7;
    private const int PhoneMax = 20;

    private readonly IClaimRepository _claims;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClaimFormService _forms;
    private readonly IClaimCollegeFormService _collegeForm;
    private readonly IPublicService _content;
    private readonly IEmailComposer _composer;
    private readonly AppLinkSettings _links;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IDeliveryDispatcher _deliveries;
    private readonly IStudentEmails _emails;

    public ClaimService(
        IClaimRepository claims, IUnitOfWork unitOfWork, IClaimFormService forms, IClaimCollegeFormService collegeForm,
        IPublicService content, IEmailComposer composer, IOptions<AppLinkSettings> links, ICurrentUser currentUser, IClock clock,
        IDeliveryDispatcher deliveries, IStudentEmails emails)
    {
        _emails = emails;
        _deliveries = deliveries;
        _content = content;
        _composer = composer;
        _links = links.Value;
        _claims = claims;
        _unitOfWork = unitOfWork;
        _forms = forms;
        _collegeForm = collegeForm;
        _currentUser = currentUser;
        _clock = clock;
    }

    // ---------- reading ----------

    public async Task<ServiceResult<ClaimDto?>> GetCurrentAsync(CancellationToken cancellationToken)
    {
        if (StudentId() is not { } studentId) return ServiceResult<ClaimDto?>.Forbidden();
        var claim = await _claims.GetCurrentAsync(studentId, cancellationToken);
        if (claim is null) return ServiceResult<ClaimDto?>.Ok(null);
        return ServiceResult<ClaimDto?>.Ok(await ToDtoAsync(claim, studentId, cancellationToken));
    }

    public async Task<ServiceResult<ClaimDto>> GetAsync(string claimNumber, CancellationToken cancellationToken)
    {
        if (StudentId() is not { } studentId) return ServiceResult<ClaimDto>.Forbidden();
        var claim = await _claims.FindAsync(studentId, claimNumber, cancellationToken);
        return claim is null ? ClaimNotFound<ClaimDto>() : ServiceResult<ClaimDto>.Ok(await ToDtoAsync(claim, studentId, cancellationToken));
    }

    public async Task<ServiceResult<ClaimReviewDto>> ReviewAsync(string claimNumber, CancellationToken cancellationToken)
    {
        if (StudentId() is not { } studentId) return ServiceResult<ClaimReviewDto>.Forbidden();
        var claim = await _claims.FindAsync(studentId, claimNumber, cancellationToken);
        if (claim is null) return ClaimNotFound<ClaimReviewDto>();

        var ctx = await LoadContextAsync(claim, studentId, cancellationToken);
        var blockers = claim.Status == ClaimStatus.Draft ? await BlockersAsync(claim, ctx, cancellationToken) : [];
        var steps = Steps(claim, ctx).Select((s, i) => new ClaimStepDto(i + 1, s.Key, s.Title, s.Valid, s.Valid ? null : s.Message)).ToList();
        return ServiceResult<ClaimReviewDto>.Ok(new ClaimReviewDto(ToDto(claim, ctx), steps, blockers));
    }

    // ---------- start and discard ----------

    public async Task<ServiceResult<ClaimDto>> StartAsync(StartClaimRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (StudentId() is not { } studentId) return ServiceResult<ClaimDto>.Forbidden();
        if (ReadOnly() is { } blocked) return ServiceResult<ClaimDto>.Forbidden(blocked.Message, blocked.ErrorCode);

        var offer = await _claims.FindOfferAsync(studentId, request.OfferSlug ?? string.Empty, cancellationToken);
        if (offer is null) return ServiceResult<ClaimDto>.NotFound("We could not find that offer.", ErrorCodes.OfferNotFound);

        // One claim in progress at a time, whatever the claim limit: a draft for another college is discarded only when the student says so.
        var draft = await _claims.GetDraftAsync(studentId, cancellationToken);
        if (draft?.OfferId == offer.Id) return ServiceResult<ClaimDto>.Ok(await ToDtoAsync(draft, studentId, cancellationToken));
        if (draft is not null && !request.DiscardDraft)
        {
            return ServiceResult<ClaimDto>.Conflict(
                ErrorCodes.ClaimDraftExists, $"You have a claim in progress for {draft.Institution.ShortName}. Discard it to start this one.");
        }

        var settings = await _claims.GetSettingsAsync(cancellationToken);
        var active = await _claims.GetActiveClaimsAsync(studentId, cancellationToken);
        var hasOpenClaim = draft is not null || active.Count > 0;
        // The withdrawn-claim lookup only runs when the setting can block.
        var withdrew = !settings.AllowClaimAfterWithdrawal && !hasOpenClaim
            && await _claims.HasWithdrawnClaimAsync(studentId, offer.TermId, cancellationToken);
        var claimAgainBlocked = ClaimRules.ClaimAgainBlocked(settings.AllowClaimAfterWithdrawal, hasOpenClaim, withdrew);
        var can = ClaimRules.Claimability(offer, offer.Term, active, settings.MaxActiveClaims, _clock.UtcNow, claimAgainBlocked);
        if (!can.CanClaim)
        {
            var code = can.ReasonCode is null or ClaimRules.OfferAdditionalStep ? ErrorCodes.OfferNotClaimable : can.ReasonCode;
            return ServiceResult<ClaimDto>.Invalid(code, can.ReasonText ?? "You cannot claim this offer right now.");
        }

        var student = await _claims.FindStudentAsync(studentId, cancellationToken);
        if (student is null) return ServiceResult<ClaimDto>.Forbidden();

        var form = await _forms.ResolveAsync(offer.InstitutionId, cancellationToken);

        Claim? created = null;
        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (draft is not null)
            {
                await _claims.RemoveDraftAsync(draft, ct);
                await _unitOfWork.SaveChangesAsync(ct);
            }

            created = await AddDraftAsync(offer, student, settings, form, ct);
            await _unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);

        return await GetAsync(created!.ClaimNumber, cancellationToken);
    }

    public async Task<ServiceResult> DiscardAsync(string claimNumber, CancellationToken cancellationToken)
    {
        if (StudentId() is not { } studentId) return ServiceResult.Forbidden();
        if (ReadOnly() is { } blocked) return ServiceResult.Forbidden(blocked.Message, blocked.ErrorCode);
        var claim = await _claims.FindAsync(studentId, claimNumber, cancellationToken);
        if (claim is null) return ClaimNotFound();
        if (claim.Status != ClaimStatus.Draft) return NotDraft();

        await _claims.RemoveDraftAsync(claim, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult.Ok();
    }

    // ---------- the five steps ----------

    public Task<ServiceResult<ClaimDto>> SaveProfileStepAsync(string claimNumber, SaveStep1Request request, CancellationToken cancellationToken) =>
        SaveAsync(claimNumber, "profile", (claim, _, now) =>
        {
            claim.ConfirmedProfileAt = request.ProfileConfirmed ? now : null;
            return null;
        }, cancellationToken);

    public Task<ServiceResult<ClaimDto>> SaveProgramStepAsync(string claimNumber, SaveStep2Request request, CancellationToken cancellationToken) =>
        SaveAsync(claimNumber, "program", (claim, _, _) =>
        {
            if (request.Undecided)
            {
                foreach (var dropped in ClaimPrograms.Clear(claim)) _claims.RemoveProgramChoice(dropped);
                return null;
            }

            IEnumerable<string> sent = request.ProgramCodes is { Count: > 0 } list ? list : request.ProgramCode is { } one ? [one] : [];
            var codes = sent.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).Distinct(StringComparer.Ordinal).ToList();
            if (codes.Count == 0) return Failure("programCode", "Choose a program or say you are not sure yet.");
            if (codes.Count > 1 && !claim.Institution.AllowMultiplePrograms)
            {
                return ServiceResult<ClaimDto>.Invalid(ErrorCodes.ClaimOneProgramOnly, $"{claim.Institution.ShortName} accepts one program. Choose one.");
            }

            var programs = codes.Select(code => claim.Institution.Programs.FirstOrDefault(p => p.Code == code && p.IsActive && p.DirectAdmissionEligible)).ToList();
            if (programs.Any(p => p is null)) return Failure("programCode", "Choose from the programs shown.");
            foreach (var dropped in ClaimPrograms.Set(claim, programs.Select(p => p!).ToList())) _claims.RemoveProgramChoice(dropped);
            return null;
        }, cancellationToken);

    public Task<ServiceResult<ClaimDto>> SaveHousingStepAsync(string claimNumber, SaveStep3Request request, CancellationToken cancellationToken) =>
        SaveAsync(claimNumber, "housing", (claim, _, _) =>
        {
            if (!Enum.IsDefined(request.HousingInterest)) return Failure("housingInterest", "Choose your housing interest.");
            if (request.HousingInterest == HousingInterest.OnCampus && !claim.Institution.HousingAvailable)
            {
                return ServiceResult<ClaimDto>.Invalid(ErrorCodes.ClaimHousingNotAvailable, $"{claim.Institution.ShortName} does not offer on-campus housing.");
            }

            claim.HousingInterest = request.HousingInterest;

            // The two extras only apply to students planning to live on campus.
            var onCampus = request.HousingInterest == HousingInterest.OnCampus;
            claim.AccommodationFlag = onCampus && request.AccommodationFlag;
            claim.LlcInterest = onCampus && request.LlcInterest;
            return null;
        }, cancellationToken);

    public Task<ServiceResult<ClaimDto>> SaveContactStepAsync(string claimNumber, SaveStep4Request request, CancellationToken cancellationToken) =>
        SaveAsync(claimNumber, "contact", (claim, student, now) =>
        {
            var email = request.Email?.Trim() ?? string.Empty;
            if (!ValidEmail(email)) return Failure("email", "Enter a valid email address.");
            var phone = string.IsNullOrWhiteSpace(request.MobilePhone) ? null : request.MobilePhone.Trim();
            if (phone is not null && (phone.Length < PhoneMin || phone.Length > PhoneMax)) return Failure("mobilePhone", "Enter a valid mobile phone number.");
            if (request.SmsOptIn && phone is null) return ServiceResult<ClaimDto>.Invalid(ErrorCodes.NotifySmsNeedsMobile, "Add a mobile phone number to get text messages.");
            var language = string.IsNullOrWhiteSpace(request.CommunicationLanguage) ? student.PreferredLanguage : request.CommunicationLanguage.Trim().ToLowerInvariant();
            if (language.Length > 5) return Failure("communicationLanguage", "Choose one of the languages shown.");

            claim.ContactEmail = email;
            claim.ContactMobilePhone = phone;
            claim.ContactSmsOptIn = request.SmsOptIn;
            claim.CommunicationLanguage = language;
            claim.ConfirmedContactAt = now;

            // Step 4 also updates the student's profile, so the next claim and the college see the same details.
            student.Email = email;
            student.MobilePhone = phone;
            student.SmsOptIn = request.SmsOptIn;
            student.PreferredLanguage = language;
            return null;
        }, cancellationToken);

    public async Task<ServiceResult<ClaimDto>> SaveAgreementsStepAsync(string claimNumber, SaveStep5Request request, CancellationToken cancellationToken)
    {
        var acknowledgments = await _claims.GetPublishedAcknowledgmentsAsync(cancellationToken);
        var consent = await _claims.GetPublishedConsentAsync(ConsentCodes.ShareWithInstitution, cancellationToken);
        return await SaveAsync(claimNumber, "agreements", (claim, student, now) =>
        {
            var accepted = request.AcceptedAcknowledgmentCodes ?? [];
            var granted = request.GrantedConsentCodes ?? [];

            var typed = Regex.Replace((request.TypedName ?? string.Empty).Trim(), @"\s+", " ");
            if (typed.Length > 0 && !LegalNames(student).Contains(typed, StringComparer.OrdinalIgnoreCase))
            {
                return Failure("typedName", "Type your full legal name exactly as it appears in your profile.");
            }

            // Replace what was saved: the student can change their mind until they submit.
            // A row for a version DHE has since replaced or retired goes too: the student accepts today's wording again.
            var currentIds = acknowledgments.Select(t => t.Id).ToHashSet();
            claim.Acknowledgments.Where(a => !accepted.Contains(a.AcknowledgmentTemplate.Code) || !currentIds.Contains(a.AcknowledgmentTemplateId)).ToList().ForEach(a => claim.Acknowledgments.Remove(a));
            foreach (var template in acknowledgments.Where(t => accepted.Contains(t.Code)))
            {
                if (claim.Acknowledgments.Any(a => a.AcknowledgmentTemplateId == template.Id)) continue;
                claim.Acknowledgments.Add(new ClaimAcknowledgment { AcknowledgmentTemplateId = template.Id, AcknowledgmentTemplate = template, TemplateVersion = template.Version, AcceptedAt = now });
            }

            claim.Consents.Where(c => c.GrantedBy == ConsentParty.Student && !granted.Contains(c.ConsentTemplate.Code)).ToList().ForEach(c => claim.Consents.Remove(c));
            if (consent is not null && granted.Contains(consent.Code) && !claim.Consents.Any(c => c.GrantedBy == ConsentParty.Student && c.ConsentTemplateId == consent.Id))
            {
                claim.Consents.Add(new ClaimConsent { ConsentTemplateId = consent.Id, ConsentTemplate = consent, TemplateVersion = consent.Version, GrantedBy = ConsentParty.Student, GrantedAt = now });
            }

            claim.TypedName = typed.Length == 0 ? null : typed;
            return null;
        }, cancellationToken);
    }

    // ---------- shared steps of every save ----------

    /// <summary>Loads the draft, runs <paramref name="apply"/>, moves the wizard on and saves. A non-null result from <paramref name="apply"/> is returned as is.</summary>
    private async Task<ServiceResult<ClaimDto>> SaveAsync(
        string claimNumber, string key, Func<Claim, Student, DateTime, ServiceResult<ClaimDto>?> apply, CancellationToken cancellationToken)
    {
        if (StudentId() is not { } studentId) return ServiceResult<ClaimDto>.Forbidden();
        if (ReadOnly() is { } blocked) return ServiceResult<ClaimDto>.Forbidden(blocked.Message, blocked.ErrorCode);
        var claim = await _claims.FindAsync(studentId, claimNumber, cancellationToken);
        if (claim is null) return ClaimNotFound<ClaimDto>();
        if (claim.Status != ClaimStatus.Draft) return ServiceResult<ClaimDto>.Invalid(ErrorCodes.ClaimNotDraft, "This claim was already submitted, so it cannot be changed.");

        var student = await _claims.FindStudentAsync(studentId, cancellationToken);
        if (student is null) return ServiceResult<ClaimDto>.Forbidden();

        var now = _clock.UtcNow;
        if (apply(claim, student, now) is { } failed) return failed;

        claim.LastSavedAt = now;
        var ctx = await LoadContextAsync(claim, studentId, cancellationToken);
        var order = Steps(claim, ctx).Select(s => s.Key).ToList();
        var position = order.IndexOf(key) + 1;
        if (position >= claim.CurrentStep) claim.CurrentStep = Math.Min(position + 1, order.Count + 1);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ServiceResult<ClaimDto>.Ok(ToDto(claim, await LoadContextAsync(claim, studentId, cancellationToken)));
    }

    // ---------- steps and blockers ----------

    private sealed record StepCheck(string Key, string Title, bool Valid, string Message);

    /// <summary>The codes the student accepted in today's Published wording; a version DHE has since replaced does not count.</summary>
    private static HashSet<string> AcceptedCurrentCodes(Claim claim, ClaimContext ctx)
    {
        var currentIds = ctx.Acknowledgments.Select(t => t.Id).ToHashSet();
        return claim.Acknowledgments.Where(a => currentIds.Contains(a.AcknowledgmentTemplateId)).Select(a => a.AcknowledgmentTemplate.Code).ToHashSet();
    }

    /// <summary>The wizard steps in the order the student sees them. "Questions from the college" appears only when the college form has visible questions.</summary>
    private static List<StepCheck> Steps(Claim claim, ClaimContext ctx)
    {
        var requiredAcknowledgments = ctx.Acknowledgments.Where(a => a.IsRequired).Select(a => a.Code);
        var acceptedCodes = AcceptedCurrentCodes(claim, ctx);
        var consentGranted = claim.Consents.Any(c => c.GrantedBy == ConsentParty.Student && c.ConsentTemplate.Code == ConsentCodes.ShareWithInstitution);

        var steps = new List<StepCheck>
        {
            new("profile", "Confirm your profile", claim.ConfirmedProfileAt is not null, "Confirm that your profile is correct."),
            ProgramStep(claim),
            new("housing", "Start term and housing", claim.HousingInterest is not null, "Choose your housing interest."),
            new("contact", "Contact and communication", claim.ConfirmedContactAt is not null, "Check your contact details."),
        };
        if (ctx.HasCollegeQuestions)
        {
            steps.Add(new("college", $"Questions from {claim.Institution.ShortName}", claim.ConfirmedClaimQuestionsAt is not null, "Answer the required questions."));
        }

        steps.Add(new("agreements", "Acknowledgments and consent",
            requiredAcknowledgments.All(acceptedCodes.Contains) && consentGranted && !string.IsNullOrWhiteSpace(claim.TypedName),
            "Accept every agreement and type your full legal name."));
        return steps;
    }

    /// <summary>
    /// Step 2 is done with a program chosen, or "not sure yet". More than one program counts only while the college allows it:
    /// when DHE turns the setting off, a draft with several must be cut back to one before it can be submitted.
    /// </summary>
    private static StepCheck ProgramStep(Claim claim)
    {
        const string Title = "Choose your program";
        if (claim.ProgramUndecided) return new("program", Title, true, string.Empty);
        if (claim.ProgramId is null) return new("program", Title, false, "Choose a program or say you are not sure yet.");
        return ClaimPrograms.Chosen(claim).Count > 1 && !claim.Institution.AllowMultiplePrograms
            ? new("program", Title, false, $"{claim.Institution.ShortName} now accepts one program. Choose one.")
            : new("program", Title, true, string.Empty);
    }

    /// <summary>Everything that would block submit right now, each with its own code (PORT-FROM-MOCK 1.2). Submit re-runs the same list.</summary>
    internal async Task<List<ClaimBlockerDto>> BlockersAsync(Claim claim, ClaimContext ctx, CancellationToken cancellationToken)
    {
        var blockers = new List<ClaimBlockerDto>();
        if (!ClaimRules.WindowOpen(claim.Term, _clock.UtcNow)) blockers.Add(new(ClaimRules.ClaimWindowClosed, "The claim window is closed."));
        if (claim.Offer.Status is not (OfferStatus.Available or OfferStatus.Claimed)) blockers.Add(new(OfferUnavailable, "This offer changed and can no longer be claimed."));
        // The claim limit from Program Settings, and one open claim per college. A draft never counts: only submitted claims do.
        var others = (await _claims.GetActiveClaimsAsync(claim.StudentId, cancellationToken)).Where(c => c.Id != claim.Id).ToList();
        if (others.Any(c => c.InstitutionId == claim.InstitutionId))
        {
            blockers.Add(new(ClaimRules.ClaimActiveExists, $"You already claimed your spot at {claim.Institution.ShortName}."));
        }
        else if (ClaimRules.LimitReached(others.Count, ctx.Settings.MaxActiveClaims))
        {
            blockers.Add(new(ClaimRules.ClaimActiveExists, others.Count == 1
                ? "You already have a claimed spot. Change your selection from Activity first."
                : $"You already hold {others.Count} claimed spots, the most allowed. Change your selection or withdraw a claim from Activity first."));
        }

        if (Steps(claim, ctx).Any(s => !s.Valid)) blockers.Add(new(StepIncomplete, "Finish every step before you submit."));
        if (claim.RequiresGuardianConsent && !GuardianGave(claim))
        {
            blockers.Add(ctx.Guardian is not null
                ? new(GuardianConsentRequired, "Ask a parent or guardian to give consent before you submit.")
                : new(NoGuardian, "You need a parent or guardian to give consent. Add one on this page, or contact DHE for help."));
        }

        return blockers;
    }

    // ---------- the DTO ----------

    internal sealed record ClaimContext(
        Student Student, IReadOnlyList<AcknowledgmentTemplate> Acknowledgments, ConsentTemplate? Consent, GuardianAccess? Access, ConsentRequest? Request, bool HasCollegeQuestions,
        ProgramSetting Settings)
    {
        public Guardian? Guardian => Access?.Guardian;
    }

    private async Task<ClaimContext> LoadContextAsync(Claim claim, Guid studentId, CancellationToken cancellationToken)
    {
        var student = await _claims.FindStudentAsync(studentId, cancellationToken) ?? throw new InvalidOperationException("The student of a claim must exist.");
        var acknowledgments = await _claims.GetPublishedAcknowledgmentsAsync(cancellationToken);
        var consent = await _claims.GetPublishedConsentAsync(ConsentCodes.ShareWithInstitution, cancellationToken);
        var access = claim.RequiresGuardianConsent ? await _claims.GetUsableGuardianAccessAsync(studentId, cancellationToken) : null;
        var request = claim.RequiresGuardianConsent ? await _claims.GetLatestConsentRequestAsync(claim.Id, cancellationToken) : null;
        return new ClaimContext(
            student, acknowledgments, consent, access, request, await _collegeForm.HasQuestionsAsync(claim, cancellationToken), await _claims.GetSettingsAsync(cancellationToken));
    }

    private async Task<ClaimDto> ToDtoAsync(Claim claim, Guid studentId, CancellationToken cancellationToken) =>
        ToDto(claim, await LoadContextAsync(claim, studentId, cancellationToken));

    private ClaimDto ToDto(Claim claim, ClaimContext ctx)
    {
        var institution = claim.Institution;
        var programs = institution.Programs.Where(p => p.IsActive && p.DirectAdmissionEligible).OrderBy(p => p.Name).Select(OfferService.ToProgramDto).ToList();
        var steps = Steps(claim, ctx);

        string Merge(string text) => AgreementText.Merge(text, claim, ctx.Student, institution.Name);

        // A draft shows today's Published wording. A submitted claim shows exactly what the student accepted, with that version.
        List<TemplateItemDto> acknowledgments;
        List<TemplateItemDto> consents;
        if (claim.Status == ClaimStatus.Draft)
        {
            var accepted = AcceptedCurrentCodes(claim, ctx);
            acknowledgments = ctx.Acknowledgments.Select(t => new TemplateItemDto(t.Code, t.Version, Merge(t.Text), t.IsRequired, accepted.Contains(t.Code))).ToList();
            var granted = claim.Consents.Any(c => c.GrantedBy == ConsentParty.Student && c.ConsentTemplate.Code == ConsentCodes.ShareWithInstitution);
            consents = ctx.Consent is null ? [] : [new TemplateItemDto(ctx.Consent.Code, ctx.Consent.Version, Merge(ctx.Consent.Text), true, granted)];
        }
        else
        {
            acknowledgments = claim.Acknowledgments.OrderBy(a => a.AcknowledgmentTemplate.SortOrder)
                .Select(a => new TemplateItemDto(a.AcknowledgmentTemplate.Code, a.TemplateVersion, Merge(a.AcknowledgmentTemplate.Text), a.AcknowledgmentTemplate.IsRequired, true)).ToList();
            consents = claim.Consents.Where(c => c.GrantedBy == ConsentParty.Student)
                .Select(c => new TemplateItemDto(c.ConsentTemplate.Code, c.TemplateVersion, Merge(c.ConsentTemplate.Text), true, true)).ToList();
        }

        var guardian = GuardianStatus(claim, ctx);
        return new ClaimDto(
            claim.ClaimNumber, claim.Status, claim.CurrentStep, claim.LastSavedAt, claim.SubmittedAt,
            OfferService.Card(claim.Offer, false), OfferService.ToDto(claim.Term), programs,
            claim.Program?.Code, claim.ProgramUndecided,
            claim.HousingInterest, institution.HousingAvailable, claim.AccommodationFlag, claim.LlcInterest,
            claim.ConfirmedProfileAt is not null, new ClaimContactDto(claim.ContactEmail, claim.ContactMobilePhone, claim.ContactSmsOptIn, claim.CommunicationLanguage),
            acknowledgments, consents, claim.TypedName,
            claim.RequiresGuardianConsent, guardian,
            ctx.HasCollegeQuestions, institution.ShortName,
            ClaimPrograms.Chosen(claim).Select(p => p.Code).ToList(), institution.AllowMultiplePrograms,
            ChangeOptions(claim, ctx.Settings));
    }

    /// <summary>What the student can do with a submitted claim right now (<see cref="ClaimWithdrawal.Options"/>).</summary>
    private ClaimChangeOptionsDto? ChangeOptions(Claim claim, ProgramSetting settings) => ClaimWithdrawal.Options(claim, settings, _clock.UtcNow);

    private static ClaimGuardianConsentDto GuardianStatus(Claim claim, ClaimContext ctx)
    {
        if (!claim.RequiresGuardianConsent) return new ClaimGuardianConsentDto(GuardianConsentStatus.NotNeeded, null, null);
        var given = claim.Consents.FirstOrDefault(c => c.GrantedBy == ConsentParty.Guardian);
        if (given is not null) return new ClaimGuardianConsentDto(GuardianConsentStatus.Given, ctx.Guardian is { } g ? $"{g.FirstName} {g.LastName}" : null, given.GrantedAt);
        if (ctx.Guardian is null) return new ClaimGuardianConsentDto(GuardianConsentStatus.NeedGuardian, null, null);
        var name = $"{ctx.Guardian.FirstName} {ctx.Guardian.LastName}";
        var status = ctx.Request?.Status switch
        {
            ConsentRequestStatus.Requested => GuardianConsentStatus.Requested,
            ConsentRequestStatus.Declined => GuardianConsentStatus.Declined,
            _ => GuardianConsentStatus.NotAsked,
        };
        return new ClaimGuardianConsentDto(status, name, null, ctx.Access?.Id, ctx.Request?.RequestedAt);
    }

    // ---------- small helpers ----------

    private Guid? StudentId() => _currentUser.StudentId;

    private (string Message, string ErrorCode)? ReadOnly() =>
        _currentUser.IsPreview ? ("Preview is read only.", ErrorCodes.PreviewReadOnly) : null;

    /// <summary>Claim, withdraw and change selection: refused for a preview, and while staff impersonate the student.</summary>
    private (string Message, string ErrorCode)? StudentOnly() =>
        ReadOnly() ?? (_currentUser.IsImpersonating ? (ImpersonationRules.StudentOnlyMessage, ErrorCodes.ImpersonationNotAllowed) : null);

    private bool NeedsGuardian(Student student, ProgramSetting settings) =>
        settings.GuardianConsentRequiredUnder18 && StudentAge.IsUnder18(student.DateOfBirth, _clock.EasternToday);

    private static bool GuardianGave(Claim claim) => claim.Consents.Any(c => c.GrantedBy == ConsentParty.Guardian);

    private static IEnumerable<string> LegalNames(Student s)
    {
        yield return $"{s.FirstName} {s.LastName}";
        if (!string.IsNullOrWhiteSpace(s.MiddleName)) yield return $"{s.FirstName} {s.MiddleName} {s.LastName}";
    }

    private static bool ValidEmail(string email) =>
        email.Length is > 0 and <= 254 && MailAddress.TryCreate(email, out var address) && address.Address == email && email.Contains('.', StringComparison.Ordinal);

    private static ServiceResult<ClaimDto> Failure(string field, string message) =>
        ServiceResult<ClaimDto>.ValidationFailed(new Dictionary<string, string[]> { [field] = [message] }, message);

    private static ServiceResult<T> ClaimNotFound<T>() => ServiceResult<T>.NotFound("We could not find that claim.");

    private static ServiceResult ClaimNotFound() => ServiceResult.NotFound("We could not find that claim.");

    private static ServiceResult NotDraft() => ServiceResult.Invalid(ErrorCodes.ClaimNotDraft, "Only a claim in progress can be discarded. A submitted claim can be withdrawn.");
}
