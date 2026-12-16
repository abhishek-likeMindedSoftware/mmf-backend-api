using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Console;

/// <summary>
/// <c>GET /api/console/overview?term=</c>: the console home page (DHE_CONSOLE_PLAN.md section 8.2 <c>OverviewDto</c>, section 11
/// Overview). Institution users get their own college's figures only. A section the caller may not see is null, not zero.
/// </summary>
public sealed record OverviewDto(
    TermRef Term,
    InstitutionRef? Institution,
    OverviewTilesDto Tiles,
    IReadOnlyList<OverviewDayCountDto> ClaimsPerDay,
    IReadOnlyList<OverviewSegmentCountDto> ClaimsBySegment,
    IReadOnlyList<OverviewFunnelStageDto> Funnel,
    IReadOnlyList<OverviewActionDto>? ActionsWaiting);

/// <summary>
/// The figures on the stat cards. Claims submitted counts Submitted, Delivered and Acknowledged claims; Delivered counts Delivered
/// and Acknowledged. <see cref="OpenWorkItems"/> is null for callers without the work queue (read-only staff, institution users).
/// </summary>
public sealed record OverviewTilesDto(
    int StudentsWithOffers,
    int Linked,
    int LinkedPercent,
    int ClaimsSubmitted,
    int Delivered,
    int Acknowledged,
    int? OpenWorkItems);

/// <summary>Claims submitted on one Eastern Time date.</summary>
public sealed record OverviewDayCountDto(DateOnly Date, int Count);

/// <summary>Claims submitted (Submitted, Delivered or Acknowledged) at colleges of one segment.</summary>
public sealed record OverviewSegmentCountDto(InstitutionSegment Segment, int Count);

/// <summary>Students at one stage of the linking funnel.</summary>
public sealed record OverviewFunnelStageDto(OverviewFunnelStage Stage, int Count);

/// <summary>One row of "Actions waiting on you": what, how many, how many overdue, and the console page that lists them.</summary>
public sealed record OverviewActionDto(string Key, string Label, int Count, int Overdue, string Route);
