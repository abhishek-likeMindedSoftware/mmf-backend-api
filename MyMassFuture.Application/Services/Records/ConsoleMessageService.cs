using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Records;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Records;

/// <inheritdoc cref="IConsoleMessageService"/>
public sealed class ConsoleMessageService : IConsoleMessageService
{
    private const int PreviewLength = 90;

    private readonly IRecordsRepository _records;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMessageNotifier _notifier;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IStudentEmails _emails;

    public ConsoleMessageService(IRecordsRepository records, IUnitOfWork unitOfWork, IMessageNotifier notifier, ICurrentUser currentUser, IClock clock,
        IStudentEmails emails)
    {
        _emails = emails;
        _records = records;
        _unitOfWork = unitOfWork;
        _notifier = notifier;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<ServiceResult<IReadOnlyList<ConsoleThreadRowDto>>> ListAsync(CancellationToken cancellationToken)
    {
        if (!Allowed()) return ServiceResult<IReadOnlyList<ConsoleThreadRowDto>>.Forbidden();
        var threads = await _records.GetThreadsForStaffAsync(ConsoleCaller.InstitutionScope(_currentUser), studentId: null, cancellationToken);
        return ServiceResult<IReadOnlyList<ConsoleThreadRowDto>>.Ok(threads.Select(Row).ToList());
    }

    public async Task<ServiceResult<ConsoleThreadDto>> GetAsync(Guid threadId, CancellationToken cancellationToken)
    {
        if (!Allowed()) return ServiceResult<ConsoleThreadDto>.Forbidden();
        var thread = await _records.FindThreadForStaffAsync(threadId, ConsoleCaller.InstitutionScope(_currentUser), cancellationToken);
        if (thread is null) return NotFound();

        // Opening a conversation reads what the student wrote.
        var now = _clock.UtcNow;
        var unread = thread.Messages.Where(m => m.SenderType == ActorType.Student && m.ReadByStaffAt is null).ToList();
        foreach (var message in unread) message.ReadByStaffAt = now;
        if (unread.Count > 0) await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<ConsoleThreadDto>.Ok(Full(thread));
    }

    public async Task<ServiceResult<ConsoleThreadDto>> ReplyAsync(Guid threadId, ReplyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Allowed()) return ServiceResult<ConsoleThreadDto>.Forbidden();
        var thread = await _records.FindThreadForStaffAsync(threadId, ConsoleCaller.InstitutionScope(_currentUser), cancellationToken);
        if (thread is null) return NotFound();
        if (thread.Status == ThreadStatus.Closed) return ServiceResult<ConsoleThreadDto>.Invalid(ErrorCodes.ThreadClosed, "This conversation is closed.");
        var body = request.Body?.Trim() ?? string.Empty;
        if (body.Length is < 2 or > 2000)
        {
            return ServiceResult<ConsoleThreadDto>.ValidationFailed(new Dictionary<string, string[]> { ["body"] = ["Write between 2 and 2,000 characters."] });
        }

        var now = _clock.UtcNow;
        var fromCollege = ConsoleCaller.InstitutionScope(_currentUser) is not null;
        var message = new Message
        {
            ThreadId = thread.Id, SenderType = fromCollege ? ActorType.Institution : ActorType.Staff, SenderUserName = _currentUser.UserName,
            Body = body, SentAt = now, ReadByStaffAt = now,
        };
        _records.AddMessage(message);
        thread.LastMessageAt = now;
        var from = fromCollege ? thread.Institution?.ShortName ?? "Your college" : "DHE";
        _records.AddNotification(new Notification
        {
            StudentId = thread.StudentId, Type = NotificationType.Message, Channel = NotificationChannel.InApp, Title = $"New message from {from}",
            Body = thread.Subject, LinkUrl = $"/portal/messages/{thread.Id}", Status = NotificationStatus.Sent, SentAt = now,
        });
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        if (!thread.Messages.Contains(message)) thread.Messages.Add(message);
        await _notifier.StudentAsync(thread.StudentId, thread.Id, cancellationToken);
        await _emails.NotifyAsync(thread.StudentId, NotificationType.Message, EmailTemplateCodes.NewMessage, $"/portal/messages/{thread.Id}", cancellationToken);
        return ServiceResult<ConsoleThreadDto>.Ok(Full(thread));
    }

    public async Task<ServiceResult<ConsoleThreadDto>> SetClosedAsync(Guid threadId, bool closed, CancellationToken cancellationToken)
    {
        if (!Allowed()) return ServiceResult<ConsoleThreadDto>.Forbidden();
        var thread = await _records.FindThreadForStaffAsync(threadId, ConsoleCaller.InstitutionScope(_currentUser), cancellationToken);
        if (thread is null) return NotFound();
        thread.Status = closed ? ThreadStatus.Closed : ThreadStatus.Open;
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await _notifier.StudentAsync(thread.StudentId, thread.Id, cancellationToken);
        return ServiceResult<ConsoleThreadDto>.Ok(Full(thread));
    }

    // ---------- helpers ----------

    private bool Allowed() => ConsoleCaller.IsStaff(_currentUser) || _currentUser.IsInRole(RoleConstants.InstitutionUser);

    private static ServiceResult<ConsoleThreadDto> NotFound() => ServiceResult<ConsoleThreadDto>.NotFound("We could not find that conversation.");

    private static int Unread(MessageThread t) => t.Messages.Count(m => m.SenderType == ActorType.Student && m.ReadByStaffAt is null);

    private static string SasidLast4(Student s) => s.Sasid.Length <= 4 ? s.Sasid : s.Sasid[^4..];

    private static ConsoleThreadRowDto Row(MessageThread t)
    {
        var last = t.Messages.OrderByDescending(m => m.SentAt).FirstOrDefault()?.Body ?? string.Empty;
        return new ConsoleThreadRowDto(
            t.Id, t.Subject, t.StudentId, $"{t.Student.FirstName} {t.Student.LastName}", SasidLast4(t.Student), RecordMapper.WithLabel(t.Institution), t.Category, t.Status,
            t.LastMessageAt, Unread(t), last.Length <= PreviewLength ? last : last[..PreviewLength] + "…");
    }

    internal static ConsoleThreadDto Full(MessageThread t) => new(
        t.Id, t.Subject, t.StudentId, $"{t.Student.FirstName} {t.Student.LastName}", SasidLast4(t.Student), RecordMapper.WithLabel(t.Institution), t.Category, t.Status,
        t.LastMessageAt, Unread(t),
        t.Messages.OrderBy(m => m.SentAt).Select(m => new ConsoleMessageDto(
            m.Id, m.SenderType, m.SenderType == ActorType.Student ? $"{t.Student.FirstName} {t.Student.LastName}" : m.SenderUserName ?? RecordMapper.SenderLabel(m, t.Institution), m.Body, m.SentAt)).ToList());
}
