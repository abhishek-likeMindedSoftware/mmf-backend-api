using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Claims;
using MyMassFuture.Application.Services.Reference;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Records;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Records;

/// <inheritdoc cref="INotificationService"/>
public sealed class NotificationService : INotificationService
{
    public const int PageSize = 20;
    private static readonly ClaimEventType[] OfferEvents = [ClaimEventType.OfferViewed, ClaimEventType.OfferSaved];
    private static readonly ClaimEventType[] ProfileEvents = [ClaimEventType.ProfileUpdated, ClaimEventType.DocumentUploaded];

    private readonly IRecordsRepository _records;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public NotificationService(IRecordsRepository records, IUnitOfWork unitOfWork, ICurrentUser currentUser, IClock clock)
    {
        _records = records;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<ServiceResult<Paged<NotificationDto>>> ListAsync(int page, CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<Paged<NotificationDto>>.Forbidden();
        page = Math.Max(1, page);
        var (items, total) = await _records.GetNotificationsAsync(studentId, page, PageSize, cancellationToken);
        return ServiceResult<Paged<NotificationDto>>.Ok(new Paged<NotificationDto>
        {
            Items = items.Select(n => new NotificationDto(n.Id, n.Type, n.Title, n.Body, n.LinkUrl, n.SentAt ?? n.CreatedAt, n.ReadAt)).ToList(),
            Page = page, PageSize = PageSize, TotalCount = total,
        });
    }

    public async Task<ServiceResult> MarkReadAsync(Guid id, CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult.Forbidden();
        if (_currentUser.IsPreview) return ServiceResult.Ok();
        var notification = await _records.FindNotificationAsync(studentId, id, cancellationToken);
        if (notification is { ReadAt: null })
        {
            notification.ReadAt = _clock.UtcNow;
            notification.Status = NotificationStatus.Read;
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> MarkAllReadAsync(CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult.Forbidden();
        if (_currentUser.IsPreview) return ServiceResult.Ok();
        var now = _clock.UtcNow;
        var unread = await _records.GetUnreadNotificationsAsync(studentId, cancellationToken);
        foreach (var notification in unread)
        {
            notification.ReadAt = now;
            notification.Status = NotificationStatus.Read;
        }

        if (unread.Count > 0) await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult<NotificationPreferencesDto>> PreferencesAsync(CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<NotificationPreferencesDto>.Forbidden();
        var student = await _records.FindStudentAsync(studentId, cancellationToken);
        if (student is null) return ServiceResult<NotificationPreferencesDto>.NotFound();
        var stored = await _records.GetNotificationPreferencesAsync(studentId, cancellationToken);

        // Every kind of notification has a row; the first visit creates the ones that are missing (in-app on, email and text off).
        var created = false;
        foreach (var type in Enum.GetValues<NotificationType>().Where(t => stored.All(p => p.Type != t)))
        {
            // Deadline reminders by email are on until the student turns them off: they are how a student hears about the claim deadline.
            var preference = new NotificationPreference { StudentId = studentId, Type = type, InApp = true, Email = type == NotificationType.Deadline };
            _records.AddNotificationPreference(preference);
            stored.Add(preference);
            created = true;
        }

        if (created && !_currentUser.IsPreview) await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<NotificationPreferencesDto>.Ok(ToDto(stored, student, await ReminderDaysAsync(cancellationToken)));
    }

    public async Task<ServiceResult<NotificationPreferencesDto>> SavePreferencesAsync(NotificationPreferencesDto request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<NotificationPreferencesDto>.Forbidden();
        if (_currentUser.IsPreview) return ServiceResult<NotificationPreferencesDto>.Forbidden("Preview is read only.", ErrorCodes.PreviewReadOnly);
        var student = await _records.FindStudentAsync(studentId, cancellationToken);
        if (student is null) return ServiceResult<NotificationPreferencesDto>.NotFound();

        var canText = !string.IsNullOrWhiteSpace(student.MobilePhone) && student.SmsOptIn;
        foreach (var item in request.Items)
        {
            if (item.Type == NotificationType.Deadline && !item.InApp)
            {
                return ServiceResult<NotificationPreferencesDto>.Invalid(ErrorCodes.NotifyDeadlineInAppLocked, "Deadline reminders always show in the portal.");
            }

            if (item.Sms && !canText)
            {
                return ServiceResult<NotificationPreferencesDto>.Invalid(ErrorCodes.NotifySmsNeedsMobile, "Add a mobile number and turn on text messages first.");
            }
        }

        var stored = await _records.GetNotificationPreferencesAsync(studentId, cancellationToken);
        foreach (var item in request.Items)
        {
            var row = stored.FirstOrDefault(p => p.Type == item.Type);
            if (row is null)
            {
                row = new NotificationPreference { StudentId = studentId, Type = item.Type };
                _records.AddNotificationPreference(row);
                stored.Add(row);
            }

            row.InApp = item.Type == NotificationType.Deadline || item.InApp;
            row.Email = item.Email;
            row.Sms = item.Sms;
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<NotificationPreferencesDto>.Ok(ToDto(stored, student, await ReminderDaysAsync(cancellationToken)));
    }

    public async Task<ServiceResult<ActivityDto>> ActivityAsync(string? filter, int page, CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<ActivityDto>.Forbidden();
        page = Math.Max(1, page);
        IReadOnlyCollection<ClaimEventType>? types = filter?.Trim().ToLowerInvariant() switch
        {
            "offers" => OfferEvents,
            "profile" => ProfileEvents,
            "claims" => Enum.GetValues<ClaimEventType>().Except(OfferEvents).Except(ProfileEvents).ToList(),
            _ => null,
        };

        var (items, total) = await _records.GetEventsAsync(studentId, types, page, PageSize, cancellationToken);
        var claims = await _records.GetSubmittedClaimsAsync(studentId, cancellationToken);
        var settings = claims.Count == 0 ? null : await _records.GetProgramSettingsAsync(cancellationToken);
        var now = _clock.UtcNow;
        return ServiceResult<ActivityDto>.Ok(new ActivityDto
        {
            Items = items.Select(RecordMapper.Event).ToList(), Page = page, PageSize = PageSize, TotalCount = total,
            Tracker = claims.Count == 0 ? null : ClaimTracker.For(claims[0]),
            Claims = claims.Select(c => new ActivityClaimDto(
                c.ClaimNumber, c.Status, c.Institution.ShortName, c.Institution.Slug, ClaimTracker.For(c)!, ClaimWithdrawal.Options(c, settings!, now))).ToList(),
        });
    }

    /// <summary>The reminder days DHE set in Program Settings.</summary>
    private async Task<int[]> ReminderDaysAsync(CancellationToken cancellationToken) =>
        [.. ReminderSchedule.Parse(await _records.GetReminderDaysAsync(cancellationToken))];

    private static NotificationPreferencesDto ToDto(IEnumerable<NotificationPreference> stored, Student student, int[] reminderDays) => new(
        stored.OrderBy(p => p.Type)
            .Select(p => new NotificationPreferenceItemDto(p.Type, p.Type == NotificationType.Deadline || p.InApp, p.Email, p.Sms, p.Type == NotificationType.Deadline)).ToList(),
        reminderDays, !string.IsNullOrWhiteSpace(student.MobilePhone) && student.SmsOptIn);
}
