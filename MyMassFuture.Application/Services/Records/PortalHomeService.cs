using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Claims;
using MyMassFuture.Application.Services.Offers;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.DTOs.Public;
using MyMassFuture.Shared.DTOs.Records;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Records;

/// <inheritdoc cref="IPortalHomeService"/>
public sealed class PortalHomeService : IPortalHomeService
{
    private const int RecentActivity = 5;
    private const int HomeTasks = 3;

    private static readonly (string Code, string Label)[] Regions =
    [
        (nameof(Region.MetroBoston), "Metro Boston"), (nameof(Region.Northeast), "Northeast"), (nameof(Region.Southeast), "Southeast"),
        (nameof(Region.Central), "Central Massachusetts"), (nameof(Region.Western), "Western Massachusetts"),
    ];

    private readonly IRecordsRepository _records;
    private readonly IClaimRepository _claims;
    private readonly ITaskService _tasks;
    private readonly IPublicService _content;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public PortalHomeService(
        IRecordsRepository records, IClaimRepository claims, ITaskService tasks, IPublicService content, IUnitOfWork unitOfWork, ICurrentUser currentUser, IClock clock)
    {
        _records = records;
        _claims = claims;
        _tasks = tasks;
        _content = content;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<ServiceResult<HomeDto>> HomeAsync(CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<HomeDto>.Forbidden();
        var student = await _records.FindStudentAsync(studentId, cancellationToken);
        var term = await _claims.GetCurrentTermAsync(cancellationToken);
        if (student is null || term is null) return ServiceResult<HomeDto>.NotFound("We could not find your record.");

        if (!_currentUser.IsPreview) await _tasks.EnsureAsync(studentId, cancellationToken);
        var offers = await _records.GetLiveOffersAsync(studentId, cancellationToken);
        var direct = offers.Where(o => o.OfferType == OfferType.DirectAdmission && o.Cost is not null).OrderBy(o => o.Cost!.EstimatedNetCost).FirstOrDefault();
        var current = await _claims.GetCurrentAsync(studentId, cancellationToken);
        var withdrawn = current is null ? await _records.GetLastWithdrawnClaimAsync(studentId, cancellationToken) : null;
        var (step, claim) = NextStepFor(student, current, withdrawn);

        var tasks = (await _records.GetTasksAsync(studentId, cancellationToken)).Where(t => t.Status != StudentTaskStatus.Done);
        var (events, _) = await _records.GetEventsAsync(studentId, null, 1, RecentActivity, cancellationToken);
        var preference = student.Preference;
        var settings = await _claims.GetSettingsAsync(cancellationToken);
        // Only a student who withdrew and has nothing in progress can be stopped from claiming again (Program Settings).
        var canClaimAgain = withdrawn is null || settings.AllowClaimAfterWithdrawal;
        var windowOpen = ClaimRules.WindowOpen(term, _clock.UtcNow);
        IReadOnlyList<Claim> active = current is null ? [] : await _claims.GetActiveClaimsAsync(studentId, cancellationToken);
        var canClaimMore = CanClaimMore(current, active, offers, settings.MaxActiveClaims, windowOpen);

        return ServiceResult<HomeDto>.Ok(new HomeDto(
            student.PreferredName ?? student.FirstName, OfferService.ToDto(term), DaysLeft(term), offers.Count, offers.Select(o => o.InstitutionId).Distinct().Count(),
            direct is null ? null : new LowestNetCostDto(direct.Cost!.EstimatedNetCost, direct.Institution.ShortName, direct.Institution.Slug),
            step, claim is null ? null : Summary(claim), claim is null ? null : ClaimTracker.For(claim),
            TaskService.Sort(tasks).Take(HomeTasks).Select(t => TaskService.ToDto(t, _clock.EasternToday)).ToList(),
            events.Select(RecordMapper.Event).ToList(),
            preference is { OnboardingSkippedAt: not null, OnboardingCompletedAt: null },
            windowOpen, canClaimAgain, active.Select(Summary).ToList(), settings.MaxActiveClaims, canClaimMore));
    }

    public async Task<ServiceResult<NavCountsDto>> NavCountsAsync(CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<NavCountsDto>.Forbidden();
        // The open task count must match the checklist, so steps the student just finished are ticked off first.
        if (!_currentUser.IsPreview) await _tasks.EnsureAsync(studentId, cancellationToken);
        return ServiceResult<NavCountsDto>.Ok(new NavCountsDto(
            await _records.CountOpenTasksAsync(studentId, cancellationToken), await _records.CountDocumentsToActOnAsync(studentId, cancellationToken),
            await _records.CountUnreadMessagesAsync(studentId, cancellationToken), await _records.CountUnreadNotificationsAsync(studentId, cancellationToken)));
    }

    public async Task<ServiceResult<WelcomeDto>> WelcomeAsync(CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<WelcomeDto>.Forbidden();
        var student = await _records.FindStudentAsync(studentId, cancellationToken);
        var term = await _claims.GetCurrentTermAsync(cancellationToken);
        if (student is null || term is null) return ServiceResult<WelcomeDto>.NotFound("We could not find your record.");
        var block = await _content.GetContentAsync(ContentBlockKeys.WelcomeIntro, student.PreferredLanguage, cancellationToken);
        if (!block.Success || block.Data is null) return ServiceResult<WelcomeDto>.NotFound("We could not find the welcome text.");
        var offers = await _records.GetLiveOffersAsync(studentId, cancellationToken);
        return ServiceResult<WelcomeDto>.Ok(new WelcomeDto(block.Data, offers.Count, offers.Select(o => o.InstitutionId).Distinct().Count(), DaysLeft(term)));
    }

    public Task<ServiceResult> SetOnboardingStepAsync(int step, CancellationToken cancellationToken) =>
        ChangeOnboardingAsync(p => p.OnboardingStep = Math.Max(p.OnboardingStep, Math.Clamp(step, 1, 3)), cancellationToken);

    public Task<ServiceResult> SkipOnboardingAsync(CancellationToken cancellationToken) =>
        ChangeOnboardingAsync(p => p.OnboardingSkippedAt = _clock.UtcNow, cancellationToken);

    public Task<ServiceResult> CompleteOnboardingAsync(CancellationToken cancellationToken) =>
        ChangeOnboardingAsync(p =>
        {
            p.OnboardingCompletedAt = _clock.UtcNow;
            p.OnboardingSkippedAt = null;
            p.OnboardingStep = 3;
        }, cancellationToken);

    public async Task<ServiceResult<LookupsDto>> LookupsAsync(CancellationToken cancellationToken)
    {
        async Task<IReadOnlyList<LookupItemDto>> Values(string category) =>
            (await _records.GetLookupValuesAsync(category, cancellationToken)).Select(l => new LookupItemDto(l.Code, l.Label)).ToList();

        return ServiceResult<LookupsDto>.Ok(new LookupsDto(
            await Values(LookupCategories.Priority),
            (await _records.GetInterestAreasAsync(cancellationToken)).Select(a => new LookupItemDto(a.Code, a.Name)).ToList(),
            Regions.Select(r => new LookupItemDto(r.Code, r.Label)).ToList(),
            await Values(LookupCategories.Language), await Values(LookupCategories.Relationship),
            await Values(LookupCategories.WithdrawReason), await Values(LookupCategories.CorrectionReason)));
    }

    // ---------- helpers ----------

    private async Task<ServiceResult> ChangeOnboardingAsync(Action<StudentPreference> change, CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult.Forbidden();
        if (_currentUser.IsPreview) return ServiceResult.Forbidden("Preview is read only.", ErrorCodes.PreviewReadOnly);
        var student = await _records.FindStudentAsync(studentId, cancellationToken);
        if (student is null) return ServiceResult.NotFound("We could not find your record.");
        student.Preference ??= new StudentPreference { StudentId = studentId };
        change(student.Preference);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult.Ok();
    }

    private (NextStep Step, Claim? Claim) NextStepFor(Student student, Claim? current, Claim? withdrawn)
    {
        var preference = student.Preference;
        if (preference is null || (preference.OnboardingCompletedAt is null && preference.OnboardingSkippedAt is null)) return (NextStep.FinishWelcome, null);
        if (current is { Status: ClaimStatus.Submitted or ClaimStatus.Delivered or ClaimStatus.Acknowledged })
        {
            return (current.Status == ClaimStatus.Acknowledged ? NextStep.Received : NextStep.Submitted, current);
        }

        if (current is { Status: ClaimStatus.Draft })
        {
            var waiting = current.RequiresGuardianConsent && current.Consents.All(c => c.GrantedBy != ConsentParty.Guardian) && current.CurrentStep >= 5;
            return (waiting ? NextStep.WaitingForConsent : NextStep.ResumeDraft, current);
        }

        return withdrawn is not null ? (NextStep.Withdrawn, withdrawn) : (NextStep.ReviewOffers, null);
    }

    /// <summary>
    /// "Claim another spot": the student holds a claim, has none in progress, is under the Program Settings limit, and has an
    /// available direct admission offer at a college they do not hold yet, while the window is open.
    /// </summary>
    private static bool CanClaimMore(Claim? current, IReadOnlyList<Claim> active, IReadOnlyList<Offer> offers, int? maxActiveClaims, bool windowOpen) =>
        windowOpen
        && active.Count > 0
        && current?.Status != ClaimStatus.Draft
        && !ClaimRules.LimitReached(active.Count, maxActiveClaims)
        && offers.Any(o => o.OfferType == OfferType.DirectAdmission && o.Status == OfferStatus.Available && active.All(c => c.InstitutionId != o.InstitutionId));

    private static ClaimSummaryDto Summary(Claim c) =>
        new(c.ClaimNumber, c.Status, c.Institution.ShortName, c.Institution.Slug, c.CurrentStep, c.LastSavedAt, c.SubmittedAt);

    private int DaysLeft(Term term) => Math.Max(0, term.ClaimDeadlineAt.Date.Subtract(_clock.UtcNow.Date).Days);
}
