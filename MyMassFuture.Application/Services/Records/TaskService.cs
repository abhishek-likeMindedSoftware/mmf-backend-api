using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Records;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Records;

/// <inheritdoc cref="ITaskService"/>
public sealed class TaskService : ITaskService
{
    private const string InstitutionToken = "{{institution}}";
    private const string SpotCode = "CLAIM_SPOT";
    private const string DocumentRequestCode = "DOCUMENT_REQUEST";
    private const string ReviewOffersCode = "REVIEW_OFFERS";
    private const string CompareCode = "COMPARE_TOP_CHOICES";
    private const string CostPlanCode = "MAKE_COST_PLAN";
    private const string InviteGuardianCode = "INVITE_GUARDIAN";
    private const string WelcomeEmailCode = "WELCOME_EMAIL";

    private static readonly TaskStage[] StageOrder = [TaskStage.ReviewOffers, TaskStage.Claim, TaskStage.AfterClaim, TaskStage.GetReady];

    private readonly IRecordsRepository _records;
    private readonly IClaimRepository _claims;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public TaskService(IRecordsRepository records, IClaimRepository claims, IUnitOfWork unitOfWork, ICurrentUser currentUser, IClock clock)
    {
        _records = records;
        _claims = claims;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<ServiceResult<IReadOnlyList<TaskDto>>> ListAsync(CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<IReadOnlyList<TaskDto>>.Forbidden();
        // A preview (staff "View as student") only reads: it never writes tasks.
        if (!_currentUser.IsPreview) await EnsureAsync(studentId, cancellationToken);
        var tasks = await _records.GetTasksAsync(studentId, cancellationToken);
        return ServiceResult<IReadOnlyList<TaskDto>>.Ok(Sort(tasks).Select(t => ToDto(t, _clock.EasternToday)).ToList());
    }

    public async Task<ServiceResult<TaskDto>> MarkDoneAsync(Guid taskId, CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<TaskDto>.Forbidden();
        if (_currentUser.IsPreview) return ServiceResult<TaskDto>.Forbidden("Preview is read only.", ErrorCodes.PreviewReadOnly);
        var task = await _records.FindTaskAsync(studentId, taskId, cancellationToken);
        if (task is null) return ServiceResult<TaskDto>.NotFound("We could not find that task.");
        if (task.TaskTemplate.CompletionMode == CompletionMode.System)
        {
            return ServiceResult<TaskDto>.Invalid(ErrorCodes.TaskSystemCompletes, "This task checks itself off when you finish the step.");
        }

        if (task.Status != StudentTaskStatus.Done)
        {
            task.Status = StudentTaskStatus.Done;
            task.CompletedAt = _clock.UtcNow;
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return ServiceResult<TaskDto>.Ok(ToDto(task, _clock.EasternToday));
    }

    public async Task<ServiceResult<TaskDto>> MarkWelcomeEmailOpenedAsync(CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<TaskDto>.Forbidden();
        if (_currentUser.IsPreview) return ServiceResult<TaskDto>.Forbidden("Preview is read only.", ErrorCodes.PreviewReadOnly);
        await EnsureAsync(studentId, cancellationToken);
        var tasks = await _records.GetTasksAsync(studentId, cancellationToken);
        var task = tasks.FirstOrDefault(t => t.TaskTemplate.Code == WelcomeEmailCode);
        if (task is null) return ServiceResult<TaskDto>.NotFound("We could not find that task.");

        // Opening the link twice changes nothing: a ticked step stays ticked.
        if (task.Status != StudentTaskStatus.Done)
        {
            task.Status = StudentTaskStatus.Done;
            task.CompletedAt = _clock.UtcNow;
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return ServiceResult<TaskDto>.Ok(ToDto(task, _clock.EasternToday));
    }

    // Home, the checklist and the menu badges load together: one student's tasks are brought up to date by one request at a time.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, SemaphoreSlim> Locks = new();

    public async Task EnsureAsync(Guid studentId, CancellationToken cancellationToken)
    {
        var gate = Locks.GetOrAdd(studentId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            await EnsureCoreAsync(studentId, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task EnsureCoreAsync(Guid studentId, CancellationToken cancellationToken)
    {
        var student = await _records.FindStudentAsync(studentId, cancellationToken);
        if (student is null) return;
        var term = await _claims.GetCurrentTermAsync(cancellationToken);
        var offers = await _records.GetLiveOffersAsync(studentId, cancellationToken);
        var claim = await _records.GetSubmittedClaimAsync(studentId, cancellationToken);
        var templates = await _records.GetTaskTemplatesAsync(cancellationToken);
        var tasks = await _records.GetTasksAsync(studentId, cancellationToken);
        var requests = await _records.GetDocumentRequestsAsync(studentId, cancellationToken);
        var now = _clock.UtcNow;
        var evidence = await _records.GetTaskEvidenceAsync(studentId, now, cancellationToken);
        var changed = false;

        // Steps the student has already taken tick themselves off, so the checklist shows what is done and what is left.
        // A submitted claim means the offers were reviewed and the choice was made, so the whole review stage is behind them.
        var claimed = claim is not null;
        var alreadyDone = new Dictionary<string, bool>(StringComparer.Ordinal)
        {
            [ReviewOffersCode] = claimed || evidence.ViewedAnOffer,
            [CompareCode] = claimed,
            [CostPlanCode] = claimed || evidence.SavedACostPlan,
            [InviteGuardianCode] = evidence.InvitedAGuardian,
        };

        var applies = new Dictionary<TaskCondition, bool>
        {
            [TaskCondition.Always] = true,
            [TaskCondition.HasOffers] = offers.Count > 0,
            [TaskCondition.NoActiveClaim] = offers.Count > 0 && claim is null,
            [TaskCondition.ClaimSubmitted] = claim is not null,
            [TaskCondition.HousingOnCampus] = claim?.HousingInterest == HousingInterest.OnCampus,
            [TaskCondition.Under18] = StudentAge.IsUnder18(student.DateOfBirth, _clock.EasternToday),
            [TaskCondition.OpenDocumentRequest] = false,
        };

        foreach (var template in templates.Where(t => t.AppliesWhen != TaskCondition.OpenDocumentRequest))
        {
            var existing = tasks.FirstOrDefault(t => t.TaskTemplateId == template.Id && t.DocumentRequestId is null);
            var needsCollege = template.Title.Contains(InstitutionToken, StringComparison.Ordinal);

            var applicable = template.Code == SpotCode ? offers.Count > 0 : applies[template.AppliesWhen] && (!needsCollege || claim is not null);
            if (!applicable)
            {
                // The claim went away (withdrawn): its follow-up tasks go with it, unless the student already ticked them off.
                if (existing is not null && template.AppliesWhen is TaskCondition.ClaimSubmitted or TaskCondition.HousingOnCampus && existing.Status != StudentTaskStatus.Done)
                {
                    _records.RemoveTask(existing);
                    tasks.Remove(existing);
                    changed = true;
                }

                continue;
            }

            if (existing is null)
            {
                existing = new StudentTask
                {
                    StudentId = studentId, TaskTemplateId = template.Id,
                    Title = needsCollege ? template.Title.Replace(InstitutionToken, claim!.Institution.ShortName, StringComparison.Ordinal) : template.Title,
                    InstitutionId = needsCollege ? claim!.InstitutionId : null,
                    DueDate = DueDate(template, term, claim),
                };
                _records.AddTask(existing);
                tasks.Add(existing);
                changed = true;
            }

            // After a withdrawal "Claim your spot" opens again.
            if (template.Code == SpotCode && claim is null && existing.Status == StudentTaskStatus.Done)
            {
                existing.Status = StudentTaskStatus.NotStarted;
                existing.CompletedAt = null;
                changed = true;
            }

            // "Claim your spot" checks itself off the moment the claim is sent.
            if (template.Code == SpotCode && claim is not null && existing.Status != StudentTaskStatus.Done)
            {
                existing.Status = StudentTaskStatus.Done;
                existing.CompletedAt = now;
                changed = true;
            }

            // Never reopened afterwards (03-business-rules.md section 7): a ticked step stays ticked.
            if (existing.Status != StudentTaskStatus.Done && alreadyDone.GetValueOrDefault(template.Code))
            {
                existing.Status = StudentTaskStatus.Done;
                existing.CompletedAt = now;
                changed = true;
            }
        }

        // A document request is a task that follows the request: open until DHE or the college accepts the upload.
        if (templates.FirstOrDefault(t => t.Code == DocumentRequestCode) is { } requestTemplate)
        {
            foreach (var request in requests)
            {
                var task = tasks.FirstOrDefault(t => t.DocumentRequestId == request.Id);
                if (task is null)
                {
                    task = new StudentTask
                    {
                        StudentId = studentId, TaskTemplateId = requestTemplate.Id, Title = request.Title,
                        InstitutionId = request.InstitutionId, DocumentRequestId = request.Id, DueDate = request.DueDate,
                    };
                    _records.AddTask(task);
                    tasks.Add(task);
                    changed = true;
                }

                if (request.Status == DocumentRequestStatus.Accepted && task.Status != StudentTaskStatus.Done)
                {
                    task.Status = StudentTaskStatus.Done;
                    task.CompletedAt = now;
                    changed = true;
                }
                else if (request.Status == DocumentRequestStatus.Returned && task.Status == StudentTaskStatus.Done)
                {
                    task.Status = StudentTaskStatus.NotStarted;
                    task.CompletedAt = null;
                    changed = true;
                }
            }
        }

        if (changed) await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    // ---------- helpers ----------

    internal static IEnumerable<StudentTask> Sort(IEnumerable<StudentTask> tasks) =>
        tasks.OrderBy(t => Array.IndexOf(StageOrder, t.TaskTemplate.Stage)).ThenBy(t => t.TaskTemplate.SortOrder).ThenBy(t => t.DueDate ?? DateOnly.MaxValue);

    internal static TaskDto ToDto(StudentTask t, DateOnly today) => new(
        t.Id, t.Title, t.TaskTemplate.Stage, t.DueDate, t.Status, t.Status != StudentTaskStatus.Done && t.DueDate is { } due && due < today,
        t.TaskTemplate.CompletionMode, t.Institution?.ShortName ?? t.DocumentRequest?.Institution?.ShortName, RecordMapper.TaskLink(t.TaskTemplate.Code));

    private static DateOnly? DueDate(TaskTemplate template, Term? term, Claim? claim)
    {
        var days = template.DueDays ?? 0;
        return template.DueRule switch
        {
            DueRule.DaysBeforeClaimDeadline when term is not null => EasternTime.DateOf(term.ClaimDeadlineAt).AddDays(-days),
            DueRule.DaysBeforeTermStart when term is not null => term.StartDate.AddDays(-days),
            DueRule.DaysAfterClaimSubmitted when claim?.SubmittedAt is { } sent => EasternTime.DateOf(sent).AddDays(days),
            _ => null,
        };
    }
}
