using System.Globalization;
using System.Text.RegularExpressions;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.DataSources;
using MyMassFuture.Application.Services.OfferFiles;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.DataSources;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.DataSources;

/// <inheritdoc cref="IDataSourceService"/>
/// <remarks>
/// Run now runs inside the request (no background worker yet, MASTER_PLAN.md D8): the run row is saved first, so a second
/// Run now gets DATA_SOURCE_RUNNING, then the source's <see cref="IDataSourceRunner"/> does the work and the run is closed
/// with its counts. A run that never ended (the process stopped) counts as running for <see cref="RunTimeout"/> only, and
/// then reads as Failed with <see cref="UnfinishedMessage"/>.
/// </remarks>
public sealed partial class DataSourceService : IDataSourceService
{
    public const int RunsMax = 100;
    public const int MappingsMax = 100;

    /// <summary>Matches <c>FieldMapping.SourceField</c>, <c>TargetEntity</c> and <c>TargetField</c>, string(60).</summary>
    public const int MappingFieldMax = 60;

    public const string ActionRunNow = "RunNow";
    public const string ActionEditMappings = "EditMappings";

    /// <summary>The run status the API sends while a run has not ended.</summary>
    public const string RunningStatus = "Running";

    /// <summary>The explicit audit entry of a staff Run now.</summary>
    public const string RunAction = "DataSource.Run";

    public const string UnfinishedMessage = "The run did not finish.";

    /// <summary>How long a run that has not ended blocks the next one.</summary>
    public static readonly TimeSpan RunTimeout = TimeSpan.FromMinutes(15);

    private const int RunMessageMax = 500;
    private const int TriggeredByMax = 100;
    private const string NotFoundMessage = "We could not find that data source.";
    private const string ReasonMessage = "Enter a reason of 10 to 500 characters.";
    private const string RunningMessage = "This data source is already running.";
    private const string InactiveMessage = "This data source is turned off.";
    private const string UploadOnlyMessage = "Files for this source are uploaded on the Offer Files page.";
    private const string NotConfiguredMessage = "This data source has no connection set up yet, so it cannot run from here.";

    private readonly IDataSourceRepository _sources;
    private readonly IEnumerable<IDataSourceRunner> _runners;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _audit;
    private readonly IClock _clock;

    public DataSourceService(
        IDataSourceRepository sources,
        IEnumerable<IDataSourceRunner> runners,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IAuditContext audit,
        IClock clock)
    {
        _sources = sources;
        _runners = runners;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _audit = audit;
        _clock = clock;
    }

    public async Task<ServiceResult<IReadOnlyList<DataSourceRowDto>>> ListAsync(CancellationToken cancellationToken)
    {
        if (!ConsoleCaller.IsStaffOperator(_currentUser))
        {
            return ServiceResult<IReadOnlyList<DataSourceRowDto>>.Forbidden();
        }

        var rows = await _sources.ListAsync(cancellationToken);
        return ServiceResult<IReadOnlyList<DataSourceRowDto>>.Ok(rows.Select(ToRow).ToList());
    }

    public async Task<ServiceResult<DataSourceDetailDto>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        ConsoleCaller.IsStaffOperator(_currentUser) ? await DetailAsync(id, cancellationToken) : ServiceResult<DataSourceDetailDto>.Forbidden();

    public async Task<ServiceResult<DataSourceRunDto>> RunAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!ConsoleCaller.IsStaffOperator(_currentUser))
        {
            return ServiceResult<DataSourceRunDto>.Forbidden();
        }

        var source = await _sources.FindAsync(id, withMappings: false, cancellationToken);
        if (source is null)
        {
            return ServiceResult<DataSourceRunDto>.NotFound(NotFoundMessage);
        }

        var runner = RunnerFor(source.Direction, source.SourceType);
        var started = _clock.UtcNow;
        var running = await _sources.IsRunningAsync(id, started - RunTimeout, cancellationToken);
        if (RunRefusal(source.IsActive, source.SourceType, runner is not null, running) is { } refusal)
        {
            return ServiceResult<DataSourceRunDto>.Conflict(refusal.Code, refusal.Message);
        }

        // Saved before the work starts, so a second Run now sees it. Until it is closed it reads as not finished.
        var run = new DataSourceRun
        {
            DataSourceId = source.Id,
            StartedAt = started,
            Status = RunStatus.Failed,
            Message = UnfinishedMessage,
            TriggeredByUserName = Shorten(_currentUser.UserName ?? _currentUser.ActorId, TriggeredByMax),
        };
        _sources.AddRun(run);
        _audit.AddAction(RunAction, nameof(DataSource), source.Id);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var outcome = await runner!.RunAsync(source.Id, cancellationToken);
        Close(source, run, outcome, _clock.UtcNow);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var saved = await _sources.GetRunAsync(run.Id, cancellationToken)
            ?? throw new InvalidOperationException($"Data source run {run.Id} was saved but cannot be read back.");
        return ServiceResult<DataSourceRunDto>.Ok(ToRunDto(saved, _clock.UtcNow), outcome.Message);
    }

    public async Task<ServiceResult<DataSourceDetailDto>> UpdateMappingsAsync(Guid id, UpdateMappingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!ConsoleCaller.IsAdministrator(_currentUser))
        {
            return ServiceResult<DataSourceDetailDto>.Forbidden();
        }

        var source = await _sources.FindAsync(id, withMappings: true, cancellationToken);
        if (source is null)
        {
            return ServiceResult<DataSourceDetailDto>.NotFound(NotFoundMessage);
        }

        if (!ReasonRules.IsValid(request.Reason))
        {
            return ServiceResult<DataSourceDetailDto>.Invalid(ErrorCodes.ReasonRequired, ReasonMessage);
        }

        var existing = source.FieldMappings.ToDictionary(m => m.Id);
        var errors = CheckMappings(request.Mappings, existing.Keys, IsOfferFileSource(source.Direction, source.SourceType), out var clean);
        if (errors.Count > 0)
        {
            return ServiceResult<DataSourceDetailDto>.ValidationFailed(errors);
        }

        var kept = clean.Where(m => m.Id is not null).Select(m => m.Id!.Value).ToHashSet();
        foreach (var removed in existing.Values.Where(m => !kept.Contains(m.Id)))
        {
            _sources.RemoveMapping(removed);
        }

        foreach (var mapping in clean)
        {
            var entity = mapping.Id is { } mappingId ? existing[mappingId] : null;
            if (entity is null)
            {
                entity = new FieldMapping { DataSourceId = source.Id };
                _sources.AddMapping(entity);
            }

            // Assigned only when different, so an unchanged mapping writes no audit row.
            Set(entity.SourceField, mapping.SourceField, v => entity.SourceField = v);
            Set(entity.TargetEntity, mapping.TargetEntity, v => entity.TargetEntity = v);
            Set(entity.TargetField, mapping.TargetField, v => entity.TargetField = v);
            Set(entity.Transform, mapping.Transform, v => entity.Transform = v);
            Set(entity.IsRequired, mapping.IsRequired, v => entity.IsRequired = v);
            Set(entity.SortOrder, mapping.SortOrder, v => entity.SortOrder = v);
        }

        _audit.Reason = request.Reason.Trim();
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var detail = await DetailAsync(id, cancellationToken);
        return detail.Success && detail.Data is not null ? ServiceResult<DataSourceDetailDto>.Ok(detail.Data, "Field mappings saved.") : detail;
    }

    // ---------- rules ----------

    /// <summary>Why the source cannot run now (an error code and a plain-language reason), or null when it can.</summary>
    public static (string Code, string Message)? RunRefusal(bool isActive, SourceType sourceType, bool hasRunner, bool running) =>
        (isActive, sourceType, hasRunner, running) switch
        {
            (false, _, _, _) => (DataSourceErrorCodes.Inactive, InactiveMessage),
            (_, SourceType.FileUpload, _, _) => (DataSourceErrorCodes.UploadOnly, UploadOnlyMessage),
            (_, _, false, _) => (DataSourceErrorCodes.NotConfigured, NotConfiguredMessage),
            (_, _, _, true) => (DataSourceErrorCodes.Running, RunningMessage),
            _ => null,
        };

    /// <summary>
    /// The source whose mappings read uploaded offer files: the inbound file upload source (02-data-model.md section 10).
    /// Its mappings must target the offer file layout (<see cref="OfferFileMapping.CheckSaved"/>).
    /// </summary>
    public static bool IsOfferFileSource(DataDirection direction, SourceType sourceType) =>
        direction == DataDirection.Inbound && sourceType == SourceType.FileUpload;

    /// <summary>
    /// Ends a run with its outcome (counts, status, message) and makes it the source's last run when it is the newest. Used by
    /// Run now, by offer file validation and by the seed, so every run is closed the same way.
    /// </summary>
    public static void Close(DataSource source, DataSourceRun run, DataSourceRunOutcome outcome, DateTime endedAt)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(outcome);
        run.EndedAt = endedAt;
        run.RecordsRead = outcome.RecordsRead;
        run.RecordsLoaded = outcome.RecordsLoaded;
        run.RecordsFailed = outcome.RecordsFailed;
        run.Status = StatusOf(outcome);
        run.Message = Shorten(outcome.Message, RunMessageMax);
        if (source.LastRunAt is null || run.StartedAt >= source.LastRunAt)
        {
            source.LastRunAt = run.StartedAt;
            source.LastRunStatus = run.Status;
        }
    }

    /// <summary>Succeeded when nothing failed (an empty run included), Failed when nothing loaded, Partial otherwise.</summary>
    public static RunStatus StatusOf(DataSourceRunOutcome outcome) => outcome switch
    {
        { RecordsFailed: 0 } => RunStatus.Succeeded,
        { RecordsLoaded: 0 } => RunStatus.Failed,
        _ => RunStatus.Partial,
    };

    /// <summary>
    /// Checks the whole list and returns the errors keyed <c>mappings[i].field</c>. <paramref name="clean"/> holds the mappings
    /// as they are saved: text trimmed, in the order of their sort order (then list order), numbered from 1.
    /// </summary>
    private static Dictionary<string, string[]> CheckMappings(
        IReadOnlyList<FieldMappingDto>? mappings, IReadOnlyCollection<Guid> existingIds, bool offerFileSource, out List<FieldMappingDto> clean)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        clean = [];
        if (mappings is null || mappings.Count == 0)
        {
            errors["mappings"] = ["Add at least one field mapping."];
            return errors;
        }

        if (mappings.Count > MappingsMax)
        {
            errors["mappings"] = [$"A data source can have at most {MappingsMax} field mappings."];
            return errors;
        }

        var sourceFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<Guid>();
        var trimmed = new List<FieldMappingDto>(mappings.Count);
        for (var i = 0; i < mappings.Count; i++)
        {
            var mapping = mappings[i];
            if (mapping is null)
            {
                errors[Key(i, "sourceField")] = ["Send every mapping in the list."];
                continue;
            }

            var sourceField = (mapping.SourceField ?? string.Empty).Trim();
            var targetEntity = (mapping.TargetEntity ?? string.Empty).Trim();
            var targetField = (mapping.TargetField ?? string.Empty).Trim();

            if (mapping.Id is { } id && (!existingIds.Contains(id) || !ids.Add(id)))
            {
                errors[Key(i, "id")] = ["This mapping is not on this data source. Reload the page and try again."];
            }

            if (sourceField.Length == 0)
            {
                errors[Key(i, "sourceField")] = ["Enter the source field."];
            }
            else if (sourceField.Length > MappingFieldMax || !SourceFieldRegex().IsMatch(sourceField))
            {
                errors[Key(i, "sourceField")] = [$"Use up to {MappingFieldMax} letters, digits, spaces, dots, dashes or underscores."];
            }
            else if (!sourceFields.Add(sourceField))
            {
                errors[Key(i, "sourceField")] = ["This source field is already mapped."];
            }

            CheckName(errors, Key(i, "targetEntity"), targetEntity, "Enter the target entity, such as Student.");
            CheckName(errors, Key(i, "targetField"), targetField, "Enter the target field, such as Sasid.");

            if (!Enum.IsDefined(mapping.Transform))
            {
                errors[Key(i, "transform")] = ["Choose a transform from the list."];
            }

            trimmed.Add(mapping with { SourceField = sourceField, TargetEntity = targetEntity, TargetField = targetField });
        }

        if (errors.Count == 0 && offerFileSource)
        {
            // In request order, so the keys point at the rows on screen.
            errors = OfferFileMapping.CheckSaved(trimmed);
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        clean = trimmed
            .Select((m, index) => (Mapping: m, Index: index))
            .OrderBy(x => x.Mapping.SortOrder)
            .ThenBy(x => x.Index)
            .Select((x, position) => x.Mapping with { SortOrder = position + 1 })
            .ToList();
        return errors;
    }

    private static void CheckName(Dictionary<string, string[]> errors, string key, string value, string missingMessage)
    {
        if (value.Length == 0)
        {
            errors[key] = [missingMessage];
        }
        else if (value.Length > MappingFieldMax || !TargetNameRegex().IsMatch(value))
        {
            errors[key] = [$"Use a name of up to {MappingFieldMax} letters and digits that starts with a capital letter, such as DateOfBirth."];
        }
    }

    private static string Key(int index, string field) => string.Create(CultureInfo.InvariantCulture, $"mappings[{index}].{field}");

    // ---------- shaping ----------

    private IDataSourceRunner? RunnerFor(DataDirection direction, SourceType sourceType) =>
        _runners.FirstOrDefault(r => r.Handles(direction, sourceType));

    private async Task<ServiceResult<DataSourceDetailDto>> DetailAsync(Guid id, CancellationToken cancellationToken)
    {
        var view = await _sources.GetAsync(id, cancellationToken);
        if (view is null)
        {
            return ServiceResult<DataSourceDetailDto>.NotFound(NotFoundMessage);
        }

        var now = _clock.UtcNow;
        var runs = await _sources.GetRunsAsync(id, RunsMax, cancellationToken);
        var mappings = await _sources.GetMappingsAsync(id, cancellationToken);
        var running = await _sources.IsRunningAsync(id, now - RunTimeout, cancellationToken);
        var row = ToRow(view);
        return ServiceResult<DataSourceDetailDto>.Ok(new DataSourceDetailDto
        {
            Id = row.Id,
            Name = row.Name,
            Direction = row.Direction,
            SourceType = row.SourceType,
            Schedule = row.Schedule,
            IsActive = row.IsActive,
            LastRunAt = row.LastRunAt,
            LastRunStatus = row.LastRunStatus,
            Runs = runs.Select(r => ToRunDto(r, now)).ToList(),
            Mappings = mappings,
            Actions = ActionsFor(view, running),
        });
    }

    private IReadOnlyList<ActionStateDto> ActionsFor(DataSourceView source, bool running)
    {
        var runRefusal = ConsoleCaller.IsStaffOperator(_currentUser)
            ? RunRefusal(source.IsActive, source.SourceType, RunnerFor(source.Direction, source.SourceType) is not null, running)?.Message
            : "Only Program Administrators and Operations Analysts can run a data source.";
        var editRefusal = ConsoleCaller.IsAdministrator(_currentUser) ? null : "Only Program Administrators can change field mappings.";
        return
        [
            new ActionStateDto(ActionRunNow, runRefusal is null, runRefusal),
            new ActionStateDto(ActionEditMappings, editRefusal is null, editRefusal),
        ];
    }

    private static DataSourceRowDto ToRow(DataSourceView s) => new()
    {
        Id = s.Id,
        Name = s.Name,
        Direction = s.Direction,
        SourceType = s.SourceType,
        Schedule = s.Schedule,
        IsActive = s.IsActive,
        LastRunAt = s.LastRunAt,
        LastRunStatus = s.LastRunStatus,
    };

    /// <summary>A run that has not ended is Running while it is recent; after <see cref="RunTimeout"/> its stored status (Failed) shows.</summary>
    private static DataSourceRunDto ToRunDto(DataSourceRunView r, DateTime now) => new(
        r.Id,
        r.StartedAt,
        r.EndedAt,
        r.EndedAt is null && r.StartedAt > now - RunTimeout ? RunningStatus : r.Status.ToString(),
        r.RecordsRead,
        r.RecordsLoaded,
        r.RecordsFailed,
        r.Message,
        r.TriggeredBy);

    private static void Set<T>(T current, T value, Action<T> assign)
    {
        if (!EqualityComparer<T>.Default.Equals(current, value))
        {
            assign(value);
        }
    }

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..max];

    [GeneratedRegex(@"^[A-Za-z0-9_][A-Za-z0-9_ .\-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex SourceFieldRegex();

    [GeneratedRegex("^[A-Z][A-Za-z0-9]*$", RegexOptions.CultureInvariant)]
    private static partial Regex TargetNameRegex();
}
