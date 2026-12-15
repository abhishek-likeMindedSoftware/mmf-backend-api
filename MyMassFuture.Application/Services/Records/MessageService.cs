using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.WorkItems;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Records;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Records;

/// <inheritdoc cref="IMessageService"/>
public sealed class MessageService : IMessageService
{
    private const int BodyMin = 2;
    private const int BodyMax = 2000;

    private readonly IRecordsRepository _records;
    private readonly WorkItemFactory _workItems;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IMessageNotifier _notifier;

    public MessageService(
        IRecordsRepository records, WorkItemFactory workItems, IUnitOfWork unitOfWork, ICurrentUser currentUser, IClock clock, IMessageNotifier? notifier = null)
    {
        _notifier = notifier ?? new NullMessageNotifier();
        _records = records;
        _workItems = workItems;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<ServiceResult<IReadOnlyList<ThreadSummaryDto>>> ListAsync(CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<IReadOnlyList<ThreadSummaryDto>>.Forbidden();
        var threads = await _records.GetThreadsAsync(studentId, cancellationToken);
        return ServiceResult<IReadOnlyList<ThreadSummaryDto>>.Ok(threads.Select(Summary).ToList());
    }

    public async Task<ServiceResult<ThreadDto>> GetAsync(Guid threadId, CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<ThreadDto>.Forbidden();
        var thread = await _records.FindThreadAsync(studentId, threadId, cancellationToken);
        return thread is null ? NotFound() : ServiceResult<ThreadDto>.Ok(Full(thread));
    }

    public async Task<ServiceResult<ThreadDto>> CreateAsync(NewThreadRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<ThreadDto>.Forbidden();
        if (_currentUser.IsPreview) return ServiceResult<ThreadDto>.Forbidden("Preview is read only.", ErrorCodes.PreviewReadOnly);

        var errors = new Dictionary<string, string[]>();
        var subject = request.Subject?.Trim() ?? string.Empty;
        if (subject.Length == 0) errors["subject"] = ["Add a subject."];
        else if (subject.Length > 160) errors["subject"] = ["Keep the subject under 160 characters."];
        if (!BodyOk(request.Body)) errors["body"] = [BodyMessage];
        if (errors.Count > 0) return ServiceResult<ThreadDto>.ValidationFailed(errors);

        Institution? institution = null;
        if (!string.IsNullOrWhiteSpace(request.InstitutionSlug)) institution = await _records.FindInstitutionBySlugAsync(request.InstitutionSlug, cancellationToken);
        Offer? offer = null;
        if (!string.IsNullOrWhiteSpace(request.OfferSlug)) offer = await _records.FindOfferBySlugAsync(studentId, request.OfferSlug, cancellationToken);
        institution ??= offer?.Institution;

        var now = _clock.UtcNow;
        var thread = new MessageThread
        {
            StudentId = studentId, InstitutionId = institution?.Id, OfferId = offer?.Id, Subject = subject, Category = ThreadCategory.Question,
            Status = ThreadStatus.Open, LastMessageAt = now,
        };
        thread.Messages.Add(new Message { SenderType = ActorType.Student, Body = request.Body!.Trim(), SentAt = now, ReadByStudentAt = now });
        _records.AddThread(thread);

        // A student's question lands in the work queue so someone answers it.
        var student = await _records.FindStudentAsync(studentId, cancellationToken);
        var who = student is null ? "A student" : $"{student.FirstName} {student.LastName}";
        await _workItems.AddAsync(WorkItemType.StudentQuestion, Priority.Normal, $"{who} asked: {subject}", studentId, nameof(MessageThread), thread.Id, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        thread.Institution = institution;
        await _notifier.StaffAsync(thread.InstitutionId, thread.Id, cancellationToken);
        return ServiceResult<ThreadDto>.Ok(Full(thread));
    }

    public async Task<ServiceResult<ThreadDto>> PostAsync(Guid threadId, PostMessageRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<ThreadDto>.Forbidden();
        if (_currentUser.IsPreview) return ServiceResult<ThreadDto>.Forbidden("Preview is read only.", ErrorCodes.PreviewReadOnly);
        var thread = await _records.FindThreadAsync(studentId, threadId, cancellationToken);
        if (thread is null) return NotFound();
        if (thread.Status == ThreadStatus.Closed) return ServiceResult<ThreadDto>.Invalid(ErrorCodes.ThreadClosed, "This conversation is closed.");
        if (!BodyOk(request.Body))
        {
            return ServiceResult<ThreadDto>.ValidationFailed(new Dictionary<string, string[]> { ["body"] = [BodyMessage] });
        }

        var now = _clock.UtcNow;
        var message = new Message { ThreadId = thread.Id, SenderType = ActorType.Student, Body = request.Body!.Trim(), SentAt = now, ReadByStudentAt = now };
        foreach (var id in (request.DocumentIds ?? []).Distinct())
        {
            // Only the student's own files can be attached.
            if (await _records.FindDocumentAsync(studentId, id, cancellationToken) is { } document) message.Attachments.Add(document);
        }

        _records.AddMessage(message);
        thread.LastMessageAt = now;
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        // Saving a message that carries the thread's id already puts it in the loaded thread's list.
        if (!thread.Messages.Contains(message)) thread.Messages.Add(message);
        await _notifier.StaffAsync(thread.InstitutionId, thread.Id, cancellationToken);
        return ServiceResult<ThreadDto>.Ok(Full(thread));
    }

    public async Task<ServiceResult> MarkReadAsync(Guid threadId, CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult.Forbidden();
        var thread = await _records.FindThreadAsync(studentId, threadId, cancellationToken);
        if (thread is null) return ServiceResult.NotFound("We could not find that conversation.");
        var now = _clock.UtcNow;
        var unread = thread.Messages.Where(m => m.SenderType != ActorType.Student && m.ReadByStudentAt is null).ToList();
        foreach (var message in unread) message.ReadByStudentAt = now;
        if (unread.Count > 0) await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult.Ok();
    }

    // ---------- helpers ----------

    private const string BodyMessage = "Write between 2 and 2,000 characters.";

    private static bool BodyOk(string? body) => body?.Trim().Length is >= BodyMin and <= BodyMax;

    private static ServiceResult<ThreadDto> NotFound() => ServiceResult<ThreadDto>.NotFound("We could not find that conversation.");

    private static ThreadSummaryDto Summary(MessageThread t) =>
        new(t.Id, t.Subject, RecordMapper.WithLabel(t.Institution), t.Category, t.Status, t.LastMessageAt, RecordMapper.Unread(t));

    private static ThreadDto Full(MessageThread t) => new(
        t.Id, t.Subject, RecordMapper.WithLabel(t.Institution), t.Category, t.Status, t.LastMessageAt, RecordMapper.Unread(t),
        t.Messages.OrderBy(m => m.SentAt).Select(m => new MessageDto(
            m.Id, m.SenderType, RecordMapper.SenderLabel(m, t.Institution), m.Body, m.SentAt,
            m.Attachments.Select(a => RecordMapper.Document(a, accepted: true)).ToList())).ToList());
}
