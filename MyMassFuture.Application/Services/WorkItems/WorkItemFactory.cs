using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.WorkItems;

/// <summary>
/// Opens work queue items for the services that raise them (linking, offer files): the next number and the due date, created
/// plus 2 business days (High: 1). Adds the item; the caller saves it with the change that raised it, in one transaction.
/// </summary>
public sealed class WorkItemFactory
{
    public const int NormalDueBusinessDays = 2;
    public const int HighDueBusinessDays = 1;

    /// <summary>The <c>RelatedEntityName</c> values the work item detail knows how to show.</summary>
    public const string LinkAttemptEntity = nameof(LinkAttempt);
    public const string OfferFileRecordEntity = nameof(OfferFileRecord);
    public const string DeliveryEntity = nameof(Delivery);
    public const string CorrectionEntity = nameof(ProfileChangeRequest);

    private readonly IWorkItemRepository _items;
    private readonly IClock _clock;

    public WorkItemFactory(IWorkItemRepository items, IClock clock)
    {
        _items = items;
        _clock = clock;
    }

    public static DateOnly DueDate(Priority priority, DateOnly created) =>
        BusinessDays.Add(created, priority == Priority.High ? HighDueBusinessDays : NormalDueBusinessDays);

    public async Task<WorkQueueItem> AddAsync(
        WorkItemType type,
        Priority priority,
        string summary,
        Guid? studentId,
        string? relatedEntityName,
        Guid? relatedEntityId,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(summary);
        var item = new WorkQueueItem
        {
            Number = await _items.NextNumberAsync(cancellationToken),
            Type = type,
            Priority = priority,
            Status = WorkItemStatus.New,
            StudentId = studentId,
            RelatedEntityName = relatedEntityName,
            RelatedEntityId = relatedEntityId,
            Summary = summary.Length <= MaxSummaryLength ? summary : summary[..MaxSummaryLength],
            DueDate = DueDate(priority, _clock.EasternToday),
        };
        _items.Add(item);
        return item;
    }

    /// <summary>The <c>Summary</c> column length.</summary>
    public const int MaxSummaryLength = 300;

    public static string LockedSummary(int failedSets) => $"Record locked after {failedSets} failed identity question sets";

    public static string UnmatchedSummary(string firstName, string lastName, DateOnly dateOfBirth, int searches) =>
        $"No record found for {firstName} {lastName}, born {dateOfBirth:yyyy-MM-dd}, after {searches} searches";

    public static string LinkedElsewhereSummary(string firstName, string lastName) =>
        $"{firstName} {lastName} matches a record already linked to a different account";

    public static string DeliveryFailedSummary(string claimNumber, string college, int attempts, string? lastError) =>
        $"Claim {claimNumber} could not be sent to {college} after {attempts} {(attempts == 1 ? "attempt" : "attempts")}"
        + (string.IsNullOrWhiteSpace(lastError) ? string.Empty : $": {lastError}");

    public static string NoChannelSummary(string claimNumber, string college, bool withdrawal) =>
        $"{(withdrawal ? "The withdrawal of claim" : "Claim")} {claimNumber} was not sent: {college} has no active delivery channel";

    public static string OfferFileErrorSummary(int failedRows, int version, int firstRow, int claimedThatDiffer)
    {
        var summary = $"{failedRows} {(failedRows == 1 ? "row" : "rows")} in offer file v{version} did not load (first: row {firstRow})";
        return claimedThatDiffer == 0
            ? summary
            : $"{summary}; {claimedThatDiffer} claimed {(claimedThatDiffer == 1 ? "offer has" : "offers have")} different figures in the file";
    }
}
