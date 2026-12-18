using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Students;
using MyMassFuture.Application.Services.Linking;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Students;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Students;

/// <inheritdoc cref="IStudentRecordService"/>
public sealed class StudentRecordService : IStudentRecordService
{
    public const int AttemptsMax = 100;

    public const string AuditUnlock = "Staff.Unlock";
    public const string AuditLink = "Staff.Link";
    public const string AuditUnlink = "Staff.Unlink";

    public const string ActionUnlock = "Unlock";
    public const string ActionLink = "LinkToStudent";
    public const string ActionUnlink = "Unlink";
    public const string ActionWithdrawClaim = "WithdrawClaim";
    public const string ActionResendConfirmation = "ResendConfirmation";
    public const string ActionViewAsStudent = "ViewAsStudent";
    public const string ActionImpersonate = "Impersonate";
    public const string ActionDelete = "Delete";

    /// <summary>The portal route the linking notices open.</summary>
    public const string PortalHomeRoute = "/portal";

    private const string ReasonMessage = "Enter a reason of at least 10 characters.";
    private const string NoOperator = "Only a Program Administrator or Operations Analyst can do this.";
    private const string NoSubmittedClaim = "The student has no submitted claim.";
    private const int SasidSuffixLength = 4;

    private readonly IStudentRepository _students;
    private readonly ILinkingRepository _linking;
    private readonly IAccountRepository _accounts;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly IClock _clock;

    public StudentRecordService(
        IStudentRepository students,
        ILinkingRepository linking,
        IAccountRepository accounts,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IAuditContext auditContext,
        IClock clock)
    {
        _students = students;
        _linking = linking;
        _accounts = accounts;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _clock = clock;
    }

    public async Task<ServiceResult<Student360Dto>> GetAsync(Guid studentId, CancellationToken cancellationToken) =>
        ConsoleCaller.IsStaff(_currentUser) ? await ReadAsync(studentId, cancellationToken) : ServiceResult<Student360Dto>.NotFound();

    public async Task<ServiceResult<StudentLinkingTabDto>> GetLinkingAsync(Guid studentId, CancellationToken cancellationToken)
    {
        var view = ConsoleCaller.IsStaff(_currentUser) ? await _students.Get360Async(studentId, cancellationToken) : null;
        if (view is null)
        {
            return ServiceResult<StudentLinkingTabDto>.NotFound();
        }

        var attempts = await _linking.GetStudentAttemptsAsync(studentId, AttemptsMax, cancellationToken);
        var failedSets = await CurrentFailedSetsAsync(studentId, cancellationToken);
        var answers = await IdentityAnswersAsync(studentId, cancellationToken);
        return ServiceResult<StudentLinkingTabDto>.Ok(new StudentLinkingTabDto(view.LinkStatus, view.LinkedAccountEmail, failedSets, attempts, answers));
    }

    /// <summary>Every active identity question with the answer the portal accepts, worked out by the same builder the portal uses.</summary>
    private async Task<IReadOnlyList<IdentityAnswerKeyDto>> IdentityAnswersAsync(Guid studentId, CancellationToken cancellationToken)
    {
        var facts = await _linking.GetIdentityFactsAsync(studentId, cancellationToken);
        if (facts is null)
        {
            return [];
        }

        var questions = await _linking.GetActiveQuestionsAsync(cancellationToken);
        return questions
            .Select(q => new IdentityAnswerKeyDto(q.Code, q.Prompt, q.IsSchoolHistory, IdentityQuestionBuilder.RightAnswer(q.SourceField, facts)))
            .ToList();
    }

    public async Task<ServiceResult<Student360Dto>> UnlockAsync(Guid studentId, ReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await CheckAsync(studentId, request.Reason, administratorOnly: false, cancellationToken) is { } failure)
        {
            return failure;
        }

        var student = (await _linking.FindStudentAsync(studentId, cancellationToken))!;
        if (student.LinkStatus != LinkStatus.Locked)
        {
            return ServiceResult<Student360Dto>.Conflict(LinkErrorCodes.StudentNotLocked, "This record is not locked.");
        }

        student.LinkStatus = LinkStatus.NotLinked;

        // An Unlocked attempt row resets the running failed set count (LinkingRepository.GetFailedSetCountAsync).
        var account = await _linking.FindLatestAccountIdAsync(studentId, cancellationToken) ?? _currentUser.UserId!.Value;
        _linking.Add(new LinkAttempt
        {
            UserId = account,
            Step = LinkStep.VerifyIdentity,
            CandidateStudentId = studentId,
            Result = LinkResult.Unlocked,
            FailedSetCount = 0,
        });
        Notify(student, "Your record is unlocked", "DHE unlocked your record. Sign in and answer the identity questions again to link it.");
        _auditContext.Reason = request.Reason.Trim();
        _auditContext.AddAction(AuditUnlock, nameof(Student), student.Id);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReadAsync(studentId, cancellationToken);
    }

    public async Task<ServiceResult<Student360Dto>> LinkAsync(Guid studentId, LinkStudentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await CheckAsync(studentId, request.Reason, administratorOnly: false, cancellationToken) is { } failure)
        {
            return failure;
        }

        var student = (await _linking.FindStudentAsync(studentId, cancellationToken))!;
        if (student.UserId is not null || student.LinkStatus is LinkStatus.LinkedByVerification or LinkStatus.LinkedByDhe)
        {
            return ServiceResult<Student360Dto>.Conflict(LinkErrorCodes.StudentAlreadyLinked, "This record is already linked to an account.");
        }

        var attempt = await _linking.FindAttemptAsync(request.LinkAttemptId, cancellationToken);
        if (attempt is null || !await _accounts.IsActiveInRolesAsync(attempt.UserId, [RoleConstants.Student], cancellationToken))
        {
            return ServiceResult<Student360Dto>.Invalid(LinkErrorCodes.AttemptInvalid, "Choose a link attempt made by an active student account.");
        }

        if (await _linking.FindLinkedStudentIdAsync(attempt.UserId, cancellationToken) is not null)
        {
            return ServiceResult<Student360Dto>.Conflict(LinkErrorCodes.AccountAlreadyLinked, "That account is already linked to another record.");
        }

        student.UserId = attempt.UserId;
        student.LinkStatus = LinkStatus.LinkedByDhe;
        student.LinkedAt = _clock.UtcNow;
        Notify(student, "Your record is linked", "DHE linked your account to your record. Sign in to see your offers.");
        _auditContext.Reason = request.Reason.Trim();
        _auditContext.AddAction(AuditLink, nameof(Student), student.Id, nameof(Student.UserId), null, attempt.UserId.ToString());
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReadAsync(studentId, cancellationToken);
    }

    public async Task<ServiceResult<Student360Dto>> UnlinkAsync(Guid studentId, ReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await CheckAsync(studentId, request.Reason, administratorOnly: true, cancellationToken) is { } failure)
        {
            return failure;
        }

        var student = (await _linking.FindStudentAsync(studentId, cancellationToken))!;
        if (student.UserId is not { } account)
        {
            return ServiceResult<Student360Dto>.Conflict(LinkErrorCodes.StudentNotLinked, "This record is not linked to an account.");
        }

        student.UserId = null;
        student.LinkStatus = LinkStatus.NotLinked;
        student.LinkedAt = null;
        var now = _clock.UtcNow;
        foreach (var token in await _accounts.FindActiveRefreshTokensAsync(account, sessionId: null, cancellationToken))
        {
            token.RevokedAt = now;
        }

        Notify(student, "Your account was unlinked", "DHE unlinked your account from your record. Contact DHE if you have questions.");
        _auditContext.Reason = request.Reason.Trim();
        _auditContext.AddAction(AuditUnlink, nameof(Student), student.Id, nameof(Student.UserId), account.ToString(), null);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReadAsync(studentId, cancellationToken);
    }

    /// <summary>The common checks of the three actions, in the order the errors are listed in the plan.</summary>
    private async Task<ServiceResult<Student360Dto>?> CheckAsync(Guid studentId, string? reason, bool administratorOnly, CancellationToken cancellationToken)
    {
        if (!ConsoleCaller.IsStaff(_currentUser) || await _students.Get360Async(studentId, cancellationToken) is null)
        {
            return ServiceResult<Student360Dto>.NotFound();
        }

        if (administratorOnly ? !ConsoleCaller.IsAdministrator(_currentUser) : !ConsoleCaller.IsStaffOperator(_currentUser))
        {
            return ServiceResult<Student360Dto>.Forbidden();
        }

        return ReasonRules.IsValid(reason) ? null : ServiceResult<Student360Dto>.Invalid(ErrorCodes.ReasonRequired, ReasonMessage);
    }

    /// <summary>An in-app notice for the student (FR 23.1). Email and SMS delivery come with the notification service.</summary>
    private void Notify(Student student, string title, string body) =>
        _linking.AddNotification(new Notification
        {
            StudentId = student.Id,
            Type = NotificationType.System,
            Channel = NotificationChannel.InApp,
            Title = title,
            Body = body,
            LinkUrl = PortalHomeRoute,
            Status = NotificationStatus.Sent,
            SentAt = _clock.UtcNow,
        });

    private async Task<int> CurrentFailedSetsAsync(Guid studentId, CancellationToken cancellationToken) =>
        await _linking.FindLatestAccountIdAsync(studentId, cancellationToken) is { } account
            ? await _linking.GetFailedSetCountAsync(account, studentId, cancellationToken)
            : 0;

    private async Task<ServiceResult<Student360Dto>> ReadAsync(Guid studentId, CancellationToken cancellationToken)
    {
        var view = await _students.Get360Async(studentId, cancellationToken);
        if (view is null)
        {
            return ServiceResult<Student360Dto>.NotFound();
        }

        // Only a record with no account is waiting on an invitation; a linked one needs no extra query.
        var invitation = view.UserId is null ? await _students.GetLatestInvitationAsync(studentId, cancellationToken) : null;
        var today = _clock.EasternToday;
        return ServiceResult<Student360Dto>.Ok(new Student360Dto
        {
            Id = view.Id,
            FirstName = view.FirstName,
            MiddleName = view.MiddleName,
            LastName = view.LastName,
            PreferredName = view.PreferredName,
            SasidLast4 = view.Sasid.Length > SasidSuffixLength ? view.Sasid[^SasidSuffixLength..] : view.Sasid,
            DateOfBirth = view.DateOfBirth,
            Age = StudentAge.On(view.DateOfBirth, today),
            IsUnder18 = StudentAge.IsUnder18(view.DateOfBirth, today),
            HighSchool = view.HighSchool,
            District = view.District,
            ClassYear = view.ClassYear,
            LinkStatus = view.LinkStatus,
            LinkedAccountEmail = view.LinkedAccountEmail,
            LinkedAt = view.LinkedAt,
            CompletenessPercent = view.CompletenessPercent,
            Counts = view.Counts,
            SubmittedClaimNumber = view.SubmittedClaimNumber,
            Invitation = invitation is null ? null : InvitationSummary(invitation),
            Actions = ActionsFor(view),
        });
    }

    /// <summary>Accepted: the account exists but the record is not verified yet. Expired: it can no longer be used.</summary>
    private StudentInvitationSummaryDto InvitationSummary(StudentInvitationView invitation) => new(
        invitation.AcceptedAt is not null ? StudentInvitationSummaryDto.Accepted
            : invitation.RevokedAt is not null || invitation.ExpiresAt <= _clock.UtcNow ? StudentInvitationSummaryDto.Expired
            : StudentInvitationSummaryDto.Sent,
        invitation.Email,
        invitation.SentAt,
        invitation.ExpiresAt,
        invitation.AcceptedAt);

    private IReadOnlyList<ActionStateDto> ActionsFor(Student360View view)
    {
        var operatorRole = ConsoleCaller.IsStaffOperator(_currentUser);
        var administrator = ConsoleCaller.IsAdministrator(_currentUser);
        var linked = view.UserId is not null;
        var locked = view.LinkStatus == LinkStatus.Locked;
        var claimed = view.SubmittedClaimNumber is not null;
        var deadlinePassed = view.SubmittedClaimChangeDeadline is { } deadline && _clock.UtcNow > deadline;
        return
        [
            new(ActionUnlock, operatorRole && locked, !operatorRole ? NoOperator : locked ? null : "The record is not locked."),
            new(ActionLink, operatorRole && !linked, !operatorRole ? NoOperator : linked ? "The record is already linked." : null),
            new(ActionUnlink, administrator && linked,
                !administrator ? "Only a Program Administrator can unlink a record." : linked ? null : "The record is not linked."),
            new(ActionWithdrawClaim, administrator && claimed && !deadlinePassed,
                !administrator ? "Only a Program Administrator can withdraw a claim."
                : !claimed ? NoSubmittedClaim
                : deadlinePassed ? "The deadline to change the selection has passed." : null),
            new(ActionResendConfirmation, operatorRole && claimed, !operatorRole ? NoOperator : claimed ? null : NoSubmittedClaim),
            new(ActionDelete, administrator && !linked && !claimed,
                !administrator ? "Only a Program Administrator can delete a student."
                : linked ? "The record is linked to an account. Unlink it first."
                : claimed ? "The student has a claim. Withdraw the claim first." : null),
            // Every staff role may look, read-only users included (DHE_CONSOLE_PLAN.md, Student 360 page).
            new(ActionViewAsStudent, linked, linked ? null : "The record is not linked to an account."),
            // Signs in to the portal as the student, so only roles that may change records (DHE_CONSOLE_PLAN.md section 7.3).
            new(ActionImpersonate, operatorRole && linked, !operatorRole ? NoOperator : linked ? null : "The record is not linked to an account."),
        ];
    }
}
