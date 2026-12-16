using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Models.DataSources;

/// <summary>A data source as the list and the detail page read it (no tracking).</summary>
public sealed record DataSourceView(
    Guid Id,
    string Name,
    DataDirection Direction,
    SourceType SourceType,
    string? Schedule,
    bool IsActive,
    DateTime? LastRunAt,
    RunStatus? LastRunStatus);

/// <summary>A run as stored; <c>TriggeredBy</c> is the display name of the staff user, or the stored name when there is no such user.</summary>
public sealed record DataSourceRunView(
    Guid Id,
    DateTime StartedAt,
    DateTime? EndedAt,
    RunStatus Status,
    int RecordsRead,
    int RecordsLoaded,
    int RecordsFailed,
    string? Message,
    string? TriggeredBy);

/// <summary>What a runner did in one run: records it read, loaded or sent, and failed, and a plain-language summary.</summary>
public sealed record DataSourceRunOutcome(int RecordsRead, int RecordsLoaded, int RecordsFailed, string Message);
