using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Linking;
using MyMassFuture.Application.Services.WorkItems;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Linking;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Linking;

/// <inheritdoc cref="ILinkingService"/>
public sealed class LinkingService : ILinkingService
{
    /// <summary>A question set must be answered within this time.</summary>
    public static readonly TimeSpan QuestionSetLifetime = TimeSpan.FromMinutes(15);

    public const int MaxNameLength = 60;
    public const int MaxEmailLength = 150;
    public const int DistractorPoolSize = 40;
    public const string QuestionCodeSeparator = ",";
    private const int SasidSuffixLength = 4;

    public const string AuditLinked = "Student.LinkedByVerification";
    public const string AuditLocked = "Student.Locked";

    private const string LockedMessage = "This record is locked. Contact DHE for help.";
    private const string NoCandidateMessage = "Find your record first.";

    private readonly ILinkingRepository _linking;
    private readonly IWorkItemRepository _workItems;
    private readonly WorkItemFactory _workItemFactory;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly IClock _clock;

    public LinkingService(
        ILinkingRepository linking,
        IWorkItemRepository workItems,
        WorkItemFactory workItemFactory,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IAuditContext auditContext,
        IClock clock)
    {
        _linking = linking;
        _workItems = workItems;
        _workItemFactory = workItemFactory;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _clock = clock;
    }

    public async Task<ServiceResult<FindRecordResponse>> FindRecordAsync(FindRecordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Caller() is not { } userId)
        {
            return ServiceResult<FindRecordResponse>.Forbidden();
        }

        var firstName = request.FirstName?.Trim() ?? string.Empty;
        var lastName = request.LastName?.Trim() ?? string.Empty;
        var errors = new Dictionary<string, string[]>();
        if (firstName.Length is 0 or > MaxNameLength)
        {
            errors["firstName"] = [$"Enter your first name ({MaxNameLength} characters or fewer)."];
        }

        if (lastName.Length is 0 or > MaxNameLength)
        {
            errors["lastName"] = [$"Enter your last name ({MaxNameLength} characters or fewer)."];
        }

        if (request.DateOfBirth == default || request.DateOfBirth > _clock.EasternToday)
        {
            errors["dateOfBirth"] = ["Enter your date of birth."];
        }

        if (errors.Count > 0)
        {
            return ServiceResult<FindRecordResponse>.ValidationFailed(errors);
        }

        if (await _linking.FindLinkedStudentIdAsync(userId, cancellationToken) is not null)
        {
            return ServiceResult<FindRecordResponse>.Conflict(LinkErrorCodes.AlreadyLinked, "Your account is already linked to a record.");
        }

        var settings = await _linking.GetSettingsAsync(cancellationToken);
        var sameName = (await _linking.GetCandidatesAsync(request.DateOfBirth, cancellationToken))
            .Where(c => c.IsActive && TextMatching.AreEquivalent(c.FirstName, firstName) && TextMatching.AreEquivalent(c.LastName, lastName))
            .ToList();
        var open = sameName.Where(c => c.LinkStatus == LinkStatus.NotLinked).ToList();
        var lockedForCaller = sameName.Count == 1 && sameName[0].LinkStatus == LinkStatus.Locked;
        var linkedElsewhere = sameName.Where(c => c.UserId is not null && c.UserId != userId).ToList();

        var attempt = new LinkAttempt
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Step = LinkStep.FindRecord,
            EnteredFirstName = firstName,
            EnteredLastName = lastName,
            EnteredDateOfBirth = request.DateOfBirth,
            EnteredEmail = Cut(_currentUser.Email ?? request.Email?.Trim(), MaxEmailLength),
            ClientIpHash = IpHash(),
        };

        if (lockedForCaller)
        {
            // The record exists but is locked: the portal shows the locked page with DHE contact details.
            attempt.CandidateStudentId = sameName[0].Id;
            attempt.Result = LinkResult.Locked;
            attempt.FailedSetCount = await _linking.GetFailedSetCountAsync(userId, sameName[0].Id, cancellationToken);
            _linking.Add(attempt);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return ServiceResult<FindRecordResponse>.Conflict(LinkErrorCodes.Locked, LockedMessage);
        }

        if (open.Count == 1)
        {
            var match = open[0];
            attempt.CandidateStudentId = match.Id;
            attempt.Result = LinkResult.Matched;
            attempt.FailedSetCount = await _linking.GetFailedSetCountAsync(userId, match.Id, cancellationToken);
            _linking.Add(attempt);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            var facts = (await _linking.GetIdentityFactsAsync(match.Id, cancellationToken))!;
            var masked = facts.LastName.Length > 0 ? $"{facts.PreferredName ?? facts.FirstName} {facts.LastName[..1]}." : facts.PreferredName ?? facts.FirstName;
            var failedFinds = await _linking.CountFailedFindsAsync(userId, cancellationToken);
            return ServiceResult<FindRecordResponse>.Ok(new FindRecordResponse(
                FindRecordResponse.Matched,
                new FindRecordMatchDto(masked, facts.HighSchool, facts.GraduationYear, Last4(facts.Sasid)),
                Math.Max(0, settings.FindRecordMaxAttempts - failedFinds)));
        }

        attempt.Result = open.Count > 1 ? LinkResult.MultipleMatches : LinkResult.NoMatch;
        _linking.Add(attempt);
        var failed = await _linking.CountFailedFindsAsync(userId, cancellationToken) + 1;
        var helpRequired = failed >= settings.FindRecordMaxAttempts;

        if (linkedElsewhere.Count > 0 && open.Count == 0)
        {
            // A record that is already linked to another account is never shown; DHE looks at it first.
            await OpenUnmatchedItemAsync(userId, attempt, Priority.High, linkedElsewhere[0].Id,
                WorkItemFactory.LinkedElsewhereSummary(firstName, lastName), cancellationToken);
        }
        else if (helpRequired)
        {
            await OpenUnmatchedItemAsync(userId, attempt, Priority.Normal, null,
                WorkItemFactory.UnmatchedSummary(firstName, lastName, request.DateOfBirth, failed), cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<FindRecordResponse>.Ok(new FindRecordResponse(
            helpRequired ? FindRecordResponse.HelpRequired : FindRecordResponse.NoMatch,
            null,
            Math.Max(0, settings.FindRecordMaxAttempts - failed)));
    }

    public async Task<ServiceResult<IdentityQuestionSetDto>> GetQuestionsAsync(CancellationToken cancellationToken)
    {
        if (Caller() is not { } userId)
        {
            return ServiceResult<IdentityQuestionSetDto>.Forbidden();
        }

        var (problem, facts) = await CandidateAsync(userId, cancellationToken);
        if (problem is not null)
        {
            return ServiceResult<IdentityQuestionSetDto>.Conflict(problem.ErrorCode!, problem.Message);
        }

        var settings = await _linking.GetSettingsAsync(cancellationToken);
        var failedSets = await _linking.GetFailedSetCountAsync(userId, facts!.StudentId, cancellationToken);
        if (failedSets >= settings.IdentityMaxFailedSets)
        {
            return ServiceResult<IdentityQuestionSetDto>.Conflict(LinkErrorCodes.Locked, LockedMessage);
        }

        var pool = await _linking.GetActiveQuestionsAsync(cancellationToken);
        var distractors = await _linking.GetDistractorPoolAsync(facts, DistractorPoolSize, cancellationToken);
        var questions = IdentityQuestionBuilder.Build(pool, facts, distractors, settings.IdentityQuestionsPerSet, Random.Shared);
        if (questions is null)
        {
            return ServiceResult<IdentityQuestionSetDto>.Conflict(
                LinkErrorCodes.NoCandidate, "We cannot check your identity online. Contact DHE and we will link your record.");
        }

        var attempt = new LinkAttempt
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Step = LinkStep.VerifyIdentity,
            CandidateStudentId = facts.StudentId,
            QuestionCodesAsked = string.Join(QuestionCodeSeparator, questions.Select(q => q.Code)),
            Result = LinkResult.Issued,
            FailedSetCount = failedSets,
            ClientIpHash = IpHash(),
        };
        _linking.Add(attempt);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<IdentityQuestionSetDto>.Ok(new IdentityQuestionSetDto(attempt.Id, questions));
    }

    public async Task<ServiceResult<VerifyIdentityResponse>> VerifyAsync(VerifyIdentityRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Caller() is not { } userId)
        {
            return ServiceResult<VerifyIdentityResponse>.Forbidden();
        }

        // A set is answered once, within its lifetime; answering it records the result on the same attempt row.
        var issued = await _linking.FindAttemptAsync(request.AttemptId, cancellationToken);
        if (issued is null || issued.UserId != userId || issued.Step != LinkStep.VerifyIdentity || issued.Result != LinkResult.Issued
            || issued.CandidateStudentId is not { } studentId
            || issued.CreatedAt + QuestionSetLifetime < _clock.UtcNow)
        {
            return ServiceResult<VerifyIdentityResponse>.Conflict(LinkErrorCodes.AttemptInvalid, "These questions have expired. Get a new set.");
        }

        if (await _linking.FindLinkedStudentIdAsync(userId, cancellationToken) is not null)
        {
            return ServiceResult<VerifyIdentityResponse>.Conflict(LinkErrorCodes.AlreadyLinked, "Your account is already linked to a record.");
        }

        var student = await _linking.FindStudentAsync(studentId, cancellationToken);
        if (student is null || !student.IsActive)
        {
            return ServiceResult<VerifyIdentityResponse>.Conflict(LinkErrorCodes.NoCandidate, NoCandidateMessage);
        }

        if (student.LinkStatus == LinkStatus.Locked)
        {
            return ServiceResult<VerifyIdentityResponse>.Conflict(LinkErrorCodes.Locked, LockedMessage);
        }

        if (student.UserId is not null || student.LinkStatus != LinkStatus.NotLinked)
        {
            return ServiceResult<VerifyIdentityResponse>.Conflict(LinkErrorCodes.NoCandidate, NoCandidateMessage);
        }

        var settings = await _linking.GetSettingsAsync(cancellationToken);
        var codes = (issued.QuestionCodesAsked ?? string.Empty).Split(QuestionCodeSeparator, StringSplitOptions.RemoveEmptyEntries);
        var pool = await _linking.GetActiveQuestionsAsync(cancellationToken);
        var asked = codes.Select(code => pool.FirstOrDefault(q => q.Code == code)).OfType<IdentityQuestionView>().ToList();
        var facts = (await _linking.GetIdentityFactsAsync(studentId, cancellationToken))!;

        // Compared in memory only; neither the answers nor the right values are written anywhere.
        var passed = asked.Count == codes.Length && IdentityQuestionBuilder.AllRight(asked, facts, request.Answers ?? []);
        var failedSets = await _linking.GetFailedSetCountAsync(userId, studentId, cancellationToken);
        if (passed)
        {
            issued.Result = LinkResult.Passed;
            issued.FailedSetCount = failedSets;
            student.UserId = userId;
            student.LinkStatus = LinkStatus.LinkedByVerification;
            student.LinkedAt = _clock.UtcNow;
            _auditContext.AddAction(AuditLinked, nameof(Student), student.Id);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return ServiceResult<VerifyIdentityResponse>.Ok(
                new VerifyIdentityResponse(VerifyIdentityResponse.Passed, Math.Max(0, settings.IdentityMaxFailedSets - failedSets)), "Your record is linked.");
        }

        failedSets++;
        issued.FailedSetCount = failedSets;
        if (failedSets >= settings.IdentityMaxFailedSets)
        {
            issued.Result = LinkResult.Locked;
            student.LinkStatus = LinkStatus.Locked;
            _auditContext.AddAction(AuditLocked, nameof(Student), student.Id);
            if (!await _workItems.HasOpenItemForStudentAsync(WorkItemType.LockedAccount, student.Id, cancellationToken))
            {
                await _workItemFactory.AddAsync(
                    WorkItemType.LockedAccount, Priority.High, WorkItemFactory.LockedSummary(failedSets),
                    student.Id, WorkItemFactory.LinkAttemptEntity, issued.Id, cancellationToken);
            }

            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return ServiceResult<VerifyIdentityResponse>.Ok(new VerifyIdentityResponse(VerifyIdentityResponse.Locked, 0), LockedMessage);
        }

        issued.Result = LinkResult.Failed;
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<VerifyIdentityResponse>.Ok(
            new VerifyIdentityResponse(VerifyIdentityResponse.Failed, settings.IdentityMaxFailedSets - failedSets),
            "Some answers did not match our records.");
    }

    public async Task<ServiceResult<LinkSummaryDto>> GetSummaryAsync(CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId)
        {
            return ServiceResult<LinkSummaryDto>.NotFound();
        }

        var summary = await _linking.GetSummaryAsync(studentId, cancellationToken);
        if (summary is null)
        {
            return ServiceResult<LinkSummaryDto>.NotFound();
        }

        return ServiceResult<LinkSummaryDto>.Ok(new LinkSummaryDto(
            summary.PreferredName ?? summary.FirstName,
            summary.OfferCount,
            summary.ClaimDeadlineAt ?? default,
            StudentAge.IsUnder18(summary.DateOfBirth, _clock.EasternToday)));
    }

    /// <summary>The record of the account's newest match, when it can still be verified.</summary>
    private async Task<(ServiceResult? Problem, IdentityFacts? Facts)> CandidateAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await _linking.FindLinkedStudentIdAsync(userId, cancellationToken) is not null)
        {
            return (ServiceResult.Conflict(LinkErrorCodes.AlreadyLinked, "Your account is already linked to a record."), null);
        }

        var match = await _linking.FindLatestMatchAsync(userId, cancellationToken);
        var facts = match?.CandidateStudentId is { } id ? await _linking.GetIdentityFactsAsync(id, cancellationToken) : null;
        if (facts is null)
        {
            return (ServiceResult.Conflict(LinkErrorCodes.NoCandidate, NoCandidateMessage), null);
        }

        return facts.LinkStatus switch
        {
            LinkStatus.Locked => (ServiceResult.Conflict(LinkErrorCodes.Locked, LockedMessage), null),
            LinkStatus.NotLinked when facts.UserId is null => (null, facts),
            _ => (ServiceResult.Conflict(LinkErrorCodes.NoCandidate, NoCandidateMessage), null),
        };
    }

    /// <summary>One open UnmatchedStudent item per account: later failed searches do not add more.</summary>
    private async Task OpenUnmatchedItemAsync(Guid userId, LinkAttempt attempt, Priority priority, Guid? studentId, string summary, CancellationToken cancellationToken)
    {
        var attemptIds = await _linking.GetAttemptIdsAsync(userId, cancellationToken);
        if (await _workItems.HasOpenItemAsync(WorkItemType.UnmatchedStudent, WorkItemFactory.LinkAttemptEntity, attemptIds, cancellationToken))
        {
            return;
        }

        await _workItemFactory.AddAsync(WorkItemType.UnmatchedStudent, priority, summary, studentId, WorkItemFactory.LinkAttemptEntity, attempt.Id, cancellationToken);
    }

    /// <summary>A signed-in student account (the StudentAccount policy says the same).</summary>
    private Guid? Caller() => _currentUser.IsInRole(RoleConstants.Student) ? _currentUser.UserId : null;

    private string? IpHash() => string.IsNullOrEmpty(_currentUser.IpAddress) ? null : SecureToken.Hash(_currentUser.IpAddress);

    private static string Last4(string sasid) => sasid.Length > SasidSuffixLength ? sasid[^SasidSuffixLength..] : sasid;

    private static string? Cut(string? value, int max) => string.IsNullOrEmpty(value) ? null : value.Length <= max ? value : value[..max];
}
