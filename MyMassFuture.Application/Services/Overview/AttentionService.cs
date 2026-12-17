using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Console;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Overview;

/// <inheritdoc cref="IAttentionService"/>
public sealed class AttentionService : IAttentionService
{
    private const string MessagesRoute = "/messages";
    private const string CorrectionsRoute = "/corrections";
    private const string DeliveriesRoute = "/deliveries";
    private const string DocumentRequestsRoute = "/document-requests";

    private readonly IAttentionRepository _attention;
    private readonly IWorkItemRepository _workItems;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public AttentionService(IAttentionRepository attention, IWorkItemRepository workItems, ICurrentUser currentUser, IClock clock)
    {
        _attention = attention;
        _workItems = workItems;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<ServiceResult<AttentionDto>> GetAsync(CancellationToken cancellationToken)
    {
        var college = ConsoleCaller.InstitutionScope(_currentUser);
        var isStaff = ConsoleCaller.IsStaff(_currentUser);
        if ((!isStaff && college is null) || college == Guid.Empty)
        {
            return ServiceResult<AttentionDto>.Forbidden();
        }

        var items = new List<AttentionItemDto>();

        // DHE's own queue, for staff who can work it (the same rule as the Overview's "Actions waiting on you").
        if (college is null && ConsoleCaller.IsStaffOperator(_currentUser))
        {
            var counts = await _workItems.GetOpenCountsAsync(_currentUser.UserId, _clock.EasternToday, cancellationToken);
            Add(items, AttentionKeys.WorkQueue, counts.AllOpen, n => $"{Plural(n, "open work item")} in the Work Queue",
                OverviewService.WorkQueueRoute);
            Add(items, AttentionKeys.Corrections, counts.ByType[WorkItemType.ProfileCorrection],
                n => $"{Plural(n, "profile correction")} to review", CorrectionsRoute);
        }

        Add(items, AttentionKeys.Messages, await _attention.CountStudentsWithUnreadMessagesAsync(college, cancellationToken),
            n => $"{Plural(n, "student")} sent messages you have not read", MessagesRoute);

        // A college waits on deliveries it has not acknowledged; DHE waits on deliveries that failed.
        var deliveryStatus = college is null ? DeliveryStatus.Failed : DeliveryStatus.Delivered;
        Add(items, AttentionKeys.Deliveries, await _attention.CountStudentsWithDeliveriesAsync(deliveryStatus, college, cancellationToken),
            n => college is null
                ? $"{Plural(n, "student")} with a failed delivery"
                : $"{Plural(n, "student")} with a delivery to acknowledge",
            OverviewService.Route(DeliveriesRoute, $"status:eq:{deliveryStatus}"));

        // Reviewing documents is for staff who can change records, and for college users.
        if (college is not null || ConsoleCaller.IsStaffOperator(_currentUser))
        {
            Add(items, AttentionKeys.DocumentRequests, await _attention.CountStudentsWithDocumentsToReviewAsync(college, cancellationToken),
                n => $"{Plural(n, "student")} with documents to review",
                OverviewService.Route(DocumentRequestsRoute, $"status:eq:{DocumentRequestStatus.Uploaded}"));
        }

        return ServiceResult<AttentionDto>.Ok(new AttentionDto(items));
    }

    /// <summary>Adds the item only when something waits; a zero never shows as a badge.</summary>
    private static void Add(List<AttentionItemDto> items, string key, int count, Func<int, string> message, string route)
    {
        if (count > 0) items.Add(new AttentionItemDto(key, count, message(count), route));
    }

    /// <summary>"1 student", "3 students": the count with the noun in singular or plural.</summary>
    private static string Plural(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";
}
