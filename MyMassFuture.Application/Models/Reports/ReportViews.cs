using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Models.Reports;

/// <summary>The common scope of the college reports: a college (a college user's own, or the staff filter) and a segment.</summary>
public sealed record ReportScope(Guid? InstitutionId, InstitutionSegment? Segment);

/// <summary>Students with an offer in the term, counted by district and link status.</summary>
public sealed record DistrictLinkCount(string District, LinkStatus LinkStatus, int Count);

public sealed record DistrictCount(string District, int Count);

/// <summary>Participation: the students with an offer by district and link status, and those who started and submitted a claim.</summary>
public sealed record ParticipationView(
    IReadOnlyList<DistrictLinkCount> Students, IReadOnlyList<DistrictCount> StartedClaim, IReadOnlyList<DistrictCount> SubmittedClaim);

public sealed record InstitutionOfferCount(string InstitutionCode, OfferStatus Status, int Count);

public sealed record InstitutionClaimCount(string InstitutionCode, ClaimStatus Status, int Count);

public sealed record InstitutionCount(string InstitutionCode, int Count);

/// <summary>Institution activity: submitted claims by college and status, and the failed deliveries of those claims.</summary>
public sealed record InstitutionActivityView(IReadOnlyList<InstitutionClaimCount> Claims, IReadOnlyList<InstitutionCount> FailedDeliveries);

/// <summary>A count in one UTC hour; the service turns hours into Eastern dates.</summary>
public sealed record HourCount(DateTime HourUtc, int Count);

/// <summary>Claims activity: claims submitted and withdrawn per UTC hour in the range.</summary>
public sealed record ClaimsActivityView(IReadOnlyList<HourCount> Submitted, IReadOnlyList<HourCount> Withdrawn);

public sealed record OfferFileReportRow(
    int Version,
    string FileName,
    OfferFileStatus Status,
    bool IsCurrent,
    DateTime? ReceivedAt,
    int TotalRows,
    int ValidRows,
    int ErrorRows,
    int DuplicateRows,
    DateTime? PublishedAt,
    int OffersCreated,
    int OffersUpdated,
    int OffersSuperseded,
    string UploadedBy);

/// <summary>Open work items of one type created in one UTC hour, split by overdue and high priority.</summary>
public sealed record OpenWorkItemCount(WorkItemType Type, DateTime CreatedHourUtc, bool Overdue, bool HighPriority, int Count);

public sealed record ResolvedWorkItem(WorkItemType Type, DateTime CreatedAt, DateTime ResolvedAt);

/// <summary>Exceptions aging: the open work items, and those resolved since the window start.</summary>
public sealed record WorkItemAgingView(IReadOnlyList<OpenWorkItemCount> Open, IReadOnlyList<ResolvedWorkItem> Resolved);

/// <summary>A saved report as listed: its definition JSON and its owner's display name.</summary>
public sealed record SavedReportView(
    Guid Id, string Name, string Dataset, string DefinitionJson, Guid OwnerId, string OwnerName, string SharedWithRoles, DateTime UpdatedAt);
