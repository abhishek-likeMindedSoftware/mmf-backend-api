using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Models.Overview;

/// <summary>The term the Overview reports on.</summary>
public sealed record OverviewTermView(Guid Id, string Code, string Name);

/// <summary>Students with an active offer in the term (scope applied), by link status.</summary>
public sealed record OverviewLinkStatusCount(LinkStatus LinkStatus, int Count);

/// <summary>Claims in the term (scope applied), by status and the segment of the college.</summary>
public sealed record OverviewClaimCount(ClaimStatus Status, InstitutionSegment Segment, int Count);

/// <summary>Claims submitted in one UTC hour; the service turns hours into Eastern Time dates (the offset is always whole hours).</summary>
public sealed record OverviewSubmittedHour(DateTime HourUtc, int Count);

/// <summary>Every figure the Overview needs from claims, offers and students, all counted in SQL.</summary>
public sealed record OverviewFiguresView(
    IReadOnlyList<OverviewLinkStatusCount> StudentsByLinkStatus,
    int StudentsWithClaim,
    int StudentsWithSubmittedClaim,
    IReadOnlyList<OverviewClaimCount> Claims,
    IReadOnlyList<OverviewSubmittedHour> SubmittedByHour);

/// <summary>What waits on a college user: deliveries not yet acknowledged and uploaded documents not yet reviewed.</summary>
public sealed record OverviewInstitutionActionsView(int DeliveredNotAcknowledged, int DocumentsToReview);
