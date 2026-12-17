using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Overview;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Console;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Overview;

/// <inheritdoc cref="IOverviewService"/>
public sealed class OverviewService : IOverviewService
{
    /// <summary>Claims per day covers this many Eastern Time dates, today included.</summary>
    public const int ClaimsPerDayDays = 30;

    /// <summary>The longest term code the query string may carry (Term.Code is short, such as FA2027).</summary>
    public const int TermCodeMaxLength = 20;

    public const string ActionDeliveredNotAcknowledged = "DeliveredNotAcknowledged";
    public const string ActionDocumentsToReview = "DocumentsToReview";

    private const string WorkQueuePath = "/work-queue";

    private static readonly string OpenWorkItemsFilter = $"status:in:{WorkItemStatus.New}|{WorkItemStatus.InProgress}";

    /// <summary>The Work Queue filtered to every open item (the menu badge and the bell link here).</summary>
    public static readonly string WorkQueueRoute = Route(WorkQueuePath, OpenWorkItemsFilter);
    private const string DeliveriesRoute = "/deliveries";
    private const string DocumentRequestsRoute = "/document-requests";

    /// <summary>Claims that reached the college or are on their way: Claims submitted on the Overview (03-business-rules.md section 4).</summary>
    public static readonly ClaimStatus[] SubmittedClaimStatuses = [ClaimStatus.Submitted, ClaimStatus.Delivered, ClaimStatus.Acknowledged];

    /// <summary>Claims the college received: Delivered on the Overview.</summary>
    public static readonly ClaimStatus[] DeliveredClaimStatuses = [ClaimStatus.Delivered, ClaimStatus.Acknowledged];

    /// <summary>Offers that no longer count as an offer to the student (replaced by a newer file, or withdrawn by DHE).</summary>
    public static readonly OfferStatus[] InactiveOfferStatuses = [OfferStatus.Superseded, OfferStatus.Withdrawn];

    public static readonly LinkStatus[] LinkedStatuses = [LinkStatus.LinkedByVerification, LinkStatus.LinkedByDhe];

    /// <summary>The "Actions waiting on you" labels for DHE staff, one per work item type.</summary>
    public static readonly IReadOnlyDictionary<WorkItemType, string> WorkItemLabels = new Dictionary<WorkItemType, string>
    {
        [WorkItemType.LockedAccount] = "Locked accounts",
        [WorkItemType.UnmatchedStudent] = "Unmatched students",
        [WorkItemType.OfferFileError] = "Offer file errors",
        [WorkItemType.DeliveryFailure] = "Delivery failures",
        [WorkItemType.ProfileCorrection] = "Profile corrections",
        [WorkItemType.StudentQuestion] = "Student questions",
    };

    private readonly IOverviewRepository _overview;
    private readonly IReferenceRepository _reference;
    private readonly IWorkItemRepository _workItems;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public OverviewService(
        IOverviewRepository overview, IReferenceRepository reference, IWorkItemRepository workItems, ICurrentUser currentUser, IClock clock)
    {
        _overview = overview;
        _reference = reference;
        _workItems = workItems;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<ServiceResult<OverviewDto>> GetAsync(string? termCode, CancellationToken cancellationToken)
    {
        // Institution users: their own college only. A college user without a college on the token sees nothing.
        var college = ConsoleCaller.InstitutionScope(_currentUser);
        var isStaff = ConsoleCaller.IsStaff(_currentUser);
        if ((!isStaff && college is null) || college == Guid.Empty)
        {
            return ServiceResult<OverviewDto>.Forbidden();
        }

        var code = termCode?.Trim();
        if (code is { Length: > TermCodeMaxLength })
        {
            return ServiceResult<OverviewDto>.ValidationFailed(
                new Dictionary<string, string[]> { ["term"] = [$"A term code has at most {TermCodeMaxLength} characters."] });
        }

        var term = await _overview.FindTermAsync(code, cancellationToken);
        if (term is null)
        {
            return ServiceResult<OverviewDto>.NotFound(string.IsNullOrEmpty(code)
                ? "No term is marked current. A Program Administrator can set one in Reference Data > Terms."
                : "We could not find that term.");
        }

        InstitutionRef? institution = null;
        if (college is { } collegeId)
        {
            institution = (await _reference.GetInstitutionsAsync(collegeId, cancellationToken)).FirstOrDefault();
            if (institution is null)
            {
                // The token names a college that is gone or inactive: nothing to show.
                return ServiceResult<OverviewDto>.Forbidden();
            }
        }

        var today = _clock.EasternToday;
        var firstDay = today.AddDays(1 - ClaimsPerDayDays);
        var figures = await _overview.GetFiguresAsync(
            term.Id, college, InactiveOfferStatuses, SubmittedClaimStatuses, EasternTime.StartOfDayUtc(firstDay), cancellationToken);

        var studentsWithOffers = figures.StudentsByLinkStatus.Sum(s => s.Count);
        var linked = figures.StudentsByLinkStatus.Where(s => LinkedStatuses.Contains(s.LinkStatus)).Sum(s => s.Count);
        var claimsSubmitted = CountClaims(figures, SubmittedClaimStatuses);

        // Work items are DHE's own queue: shown to staff who can open it, left out for read-only staff and college users.
        var canWorkQueue = college is null && ConsoleCaller.IsStaffOperator(_currentUser);
        int? openWorkItems = null;
        IReadOnlyList<OverviewActionDto>? actions = null;
        if (canWorkQueue)
        {
            var counts = await _workItems.GetOpenCountsAsync(_currentUser.UserId, today, cancellationToken);
            openWorkItems = counts.AllOpen;
            actions = Enum.GetValues<WorkItemType>()
                .Select(type => new OverviewActionDto(
                    type.ToString(), WorkItemLabels[type], counts.ByType[type], counts.OverdueByType[type], WorkQueueRouteFor(type)))
                .ToList();
        }
        else if (college is { } scopedCollege)
        {
            var waiting = await _overview.GetInstitutionActionsAsync(scopedCollege, cancellationToken);
            actions =
            [
                new(ActionDeliveredNotAcknowledged, "Delivered, not yet acknowledged", waiting.DeliveredNotAcknowledged, 0,
                    Route(DeliveriesRoute, $"status:eq:{DeliveryStatus.Delivered}")),
                new(ActionDocumentsToReview, "Documents to review", waiting.DocumentsToReview, 0,
                    Route(DocumentRequestsRoute, $"status:eq:{DocumentRequestStatus.Uploaded}")),
            ];
        }

        return ServiceResult<OverviewDto>.Ok(new OverviewDto(
            new TermRef(term.Code, term.Name),
            institution,
            new OverviewTilesDto(
                studentsWithOffers,
                linked,
                Percent(linked, studentsWithOffers),
                claimsSubmitted,
                CountClaims(figures, DeliveredClaimStatuses),
                CountClaims(figures, [ClaimStatus.Acknowledged]),
                openWorkItems),
            ClaimsPerDay(figures.SubmittedByHour, firstDay),
            ClaimsBySegment(figures.Claims, institution),
            [
                new(OverviewFunnelStage.Offers, studentsWithOffers),
                new(OverviewFunnelStage.Linked, linked),
                new(OverviewFunnelStage.ClaimStarted, figures.StudentsWithClaim),
                new(OverviewFunnelStage.Submitted, figures.StudentsWithSubmittedClaim),
            ],
            actions));
    }

    /// <summary>A whole percentage, half up (310 of 400 is 78).</summary>
    public static int Percent(int part, int whole) => whole <= 0 ? 0 : (int)Math.Round(part * 100m / whole, MidpointRounding.AwayFromZero);

    private static int CountClaims(OverviewFiguresView figures, IReadOnlyCollection<ClaimStatus> statuses) =>
        figures.Claims.Where(c => statuses.Contains(c.Status)).Sum(c => c.Count);

    /// <summary>One entry per Eastern date from <paramref name="firstDay"/> to today, zero when nothing was submitted.</summary>
    private static List<OverviewDayCountDto> ClaimsPerDay(IReadOnlyList<OverviewSubmittedHour> hours, DateOnly firstDay)
    {
        var byDate = hours
            .GroupBy(h => EasternTime.DateOf(DateTime.SpecifyKind(h.HourUtc, DateTimeKind.Utc)))
            .ToDictionary(g => g.Key, g => g.Sum(h => h.Count));
        return Enumerable.Range(0, ClaimsPerDayDays)
            .Select(offset => firstDay.AddDays(offset))
            .Select(date => new OverviewDayCountDto(date, byDate.GetValueOrDefault(date)))
            .ToList();
    }

    /// <summary>Every segment for DHE staff (zero bars included); the college's own segment, one bar, for its users.</summary>
    private static List<OverviewSegmentCountDto> ClaimsBySegment(IReadOnlyList<OverviewClaimCount> claims, InstitutionRef? institution)
    {
        InstitutionSegment[] segments = institution is null ? Enum.GetValues<InstitutionSegment>() : [institution.Segment];
        return segments
            .Select(segment => new OverviewSegmentCountDto(
                segment, claims.Where(c => c.Segment == segment && SubmittedClaimStatuses.Contains(c.Status)).Sum(c => c.Count)))
            .ToList();
    }

    /// <summary>The Work Queue filtered to the open items of one type, as its count cards link (DataGrid URL state).</summary>
    private static string WorkQueueRouteFor(WorkItemType type) =>
        Route(WorkQueuePath, OpenWorkItemsFilter, $"type:in:{type}");

    /// <summary>A console route with DataGrid <c>filter</c> parameters (DHE_CONSOLE_PLAN.md section 8.1).</summary>
    public static string Route(string path, params string[] filters) =>
        $"{path}?{string.Join('&', filters.Select(f => $"filter={Uri.EscapeDataString(f)}"))}";
}
