using System.Globalization;
using System.Text;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.DataSources;
using MyMassFuture.Application.Models.OfferFiles;
using MyMassFuture.Application.Services.DataSources;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Application.Services.WorkItems;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.OfferFiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.OfferFiles;

/// <inheritdoc cref="IOfferFileService"/>
public sealed class OfferFileService : IOfferFileService
{
    public const int HistoryMax = 200;

    /// <summary>The longest value a Fix may put in one column.</summary>
    public const int MaxFixValueLength = 500;

    /// <summary>The <c>OfferFile.FileName</c> column length.</summary>
    public const int MaxFileNameLength = 200;

    public const string StepReceived = "Received";
    public const string StepValidated = "Validated";
    public const string StepPublished = "Published";

    public const string ActionValidate = "Validate";
    public const string ActionReprocess = "Reprocess";
    public const string ActionPublish = "Publish";

    private const string SystemActor = "System";

    private readonly IOfferFileRepository _files;
    private readonly IDataSourceRepository _sources;
    private readonly IReferenceRepository _reference;
    private readonly IWorkItemRepository _workItems;
    private readonly WorkItemFactory _workItemFactory;
    private readonly IFileStorage _storage;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IGridService _grid;

    public OfferFileService(
        IOfferFileRepository files,
        IDataSourceRepository sources,
        IReferenceRepository reference,
        IWorkItemRepository workItems,
        WorkItemFactory workItemFactory,
        IFileStorage storage,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IClock clock,
        IGridService grid)
    {
        _files = files;
        _sources = sources;
        _reference = reference;
        _workItems = workItems;
        _workItemFactory = workItemFactory;
        _storage = storage;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
        _grid = grid;
    }

    public Task<ServiceResult<GridResult<OfferFileRowDto>>> GetFilesAsync(GridQuery query, CancellationToken cancellationToken) =>
        Allowed() ? _grid.PageAsync(OfferFileGrids.Files, _files.GridRows(), query, cancellationToken) : Task.FromResult(ServiceResult<GridResult<OfferFileRowDto>>.Forbidden());

    public Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetFileValuesAsync(GridValuesQuery query, CancellationToken cancellationToken) =>
        Allowed() ? _grid.ValuesAsync(OfferFileGrids.Files, _files.GridRows(), query, cancellationToken) : Task.FromResult(ServiceResult<IReadOnlyList<ColumnValueDto>>.Forbidden());

    public Task<ServiceResult<GridFile>> ExportFilesAsync(GridExportQuery query, CancellationToken cancellationToken) =>
        Allowed() ? _grid.ExportAsync(OfferFileGrids.Files, _files.GridRows(), query, cancellationToken) : Task.FromResult(ServiceResult<GridFile>.Forbidden());

    public ServiceResult<GridFile> GetTemplate()
    {
        if (!Allowed())
        {
            return ServiceResult<GridFile>.Forbidden();
        }

        IReadOnlyList<IReadOnlyList<object?>> example = [OfferFileLayout.Columns.Select(c => (object?)OfferFileLayout.TemplateExample[c]).ToList()];
        var content = GridFileWriter.WriteTable(GridExportFormat.Csv, "Offer file", OfferFileLayout.Columns, example);
        return ServiceResult<GridFile>.Ok(new GridFile(OfferFileLayout.TemplateFileName, GridFileWriter.CsvContentType, content));
    }

    public async Task<ServiceResult<OfferFileRowDto>> UploadAsync(OfferFileUpload upload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(upload);
        if (!Allowed())
        {
            return ServiceResult<OfferFileRowDto>.Forbidden();
        }

        var fileName = Path.GetFileName(upload.FileName ?? string.Empty).Trim();
        if (fileName.Length == 0 || !string.Equals(Path.GetExtension(fileName), OfferFileLayout.Extension, StringComparison.OrdinalIgnoreCase))
        {
            return ServiceResult<OfferFileRowDto>.Invalid(OfferFileErrorCodes.NotCsv, "Choose a .csv file.");
        }

        if (fileName.Length > MaxFileNameLength)
        {
            return ServiceResult<OfferFileRowDto>.ValidationFailed(
                new Dictionary<string, string[]> { ["file"] = [$"The file name must be {MaxFileNameLength} characters or fewer."] });
        }

        if (upload.Length > OfferFileLayout.MaxBytes)
        {
            return ServiceResult<OfferFileRowDto>.Invalid(OfferFileErrorCodes.TooLarge, $"The file is larger than {OfferFileLayout.MaxBytes / (1024 * 1024)} MB.");
        }

        var termCode = upload.TermCode?.Trim() ?? string.Empty;
        var termId = termCode.Length == 0 ? null : await _reference.FindTermIdAsync(termCode, cancellationToken);
        if (termId is not { } term)
        {
            return ServiceResult<OfferFileRowDto>.ValidationFailed(new Dictionary<string, string[]> { ["termCode"] = ["Choose a term."] });
        }

        // Read at most one byte past the limit, so a stream longer than its declared length is still refused.
        using var buffer = new MemoryStream();
        await StreamLimits.CopyLimitedAsync(upload.Content, buffer, OfferFileLayout.MaxBytes + 1, cancellationToken);
        if (buffer.Length > OfferFileLayout.MaxBytes)
        {
            return ServiceResult<OfferFileRowDto>.Invalid(OfferFileErrorCodes.TooLarge, $"The file is larger than {OfferFileLayout.MaxBytes / (1024 * 1024)} MB.");
        }

        IReadOnlyList<IReadOnlyList<string>> lines;
        try
        {
            lines = Csv.Parse(Decode(buffer));
        }
        catch (Exception ex) when (ex is FormatException or DecoderFallbackException)
        {
            return ServiceResult<OfferFileRowDto>.Invalid(OfferFileErrorCodes.NotCsv, "The file is not a readable CSV file.");
        }

        // The headings come from the offer file source's field mappings (the layout itself when it has none).
        var (_, mapping) = await OfferFileSourceAsync(cancellationToken);
        if (lines.Count == 0 || !mapping.HeaderMatches(lines[0].Select(h => h.Trim()).ToList()))
        {
            return ServiceResult<OfferFileRowDto>.Invalid(
                OfferFileErrorCodes.HeaderMismatch, $"The header row must have these columns: {string.Join(", ", mapping.SourceFields)}.");
        }

        if (lines.Count == 1)
        {
            return ServiceResult<OfferFileRowDto>.Invalid(OfferFileErrorCodes.NotCsv, "The file has no rows after the header.");
        }

        buffer.Position = 0;
        var storageKey = await _storage.SaveAsync(OfferFileLayout.StorageFolder, fileName, buffer, cancellationToken);
        var header = lines[0].Select(h => h.Trim()).ToList();
        var file = new OfferFile
        {
            Id = Guid.NewGuid(),
            FileName = fileName,
            TermId = term,
            Version = await _files.NextVersionAsync(term, cancellationToken),
            Status = OfferFileStatus.Received,
            StorageKey = storageKey,
            UploadedByUserName = _currentUser.UserName ?? _currentUser.ActorId,
            ReceivedAt = _clock.UtcNow,
        };
        var records = new List<OfferFileRecord>(lines.Count - 1);
        for (var i = 1; i < lines.Count; i++)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var c = 0; c < header.Count; c++)
            {
                values[header[c]] = c < lines[i].Count ? lines[i][c] : string.Empty;
            }

            records.Add(OfferFileValidator.NewRecord(file.Id, i, mapping.ToLayout(values)));
        }

        file.TotalRows = records.Count;
        _files.Add(file);
        _files.AddRecords(records);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<OfferFileRowDto>.Ok(OfferFileGrids.ToFileRow((await _files.GetRowAsync(file.Id, cancellationToken))!), "The file was uploaded.");
    }

    public async Task<ServiceResult<OfferFileDetailDto>> GetFileAsync(Guid id, CancellationToken cancellationToken) =>
        Allowed() ? await DetailAsync(id, cancellationToken) : ServiceResult<OfferFileDetailDto>.Forbidden();

    public async Task<ServiceResult<GridResult<OfferFileRecordDto>>> GetRecordsAsync(Guid id, GridQuery query, CancellationToken cancellationToken) =>
        await FileExistsAsync(id, cancellationToken) is { } failure
            ? ServiceResult<GridResult<OfferFileRecordDto>>.NotFound(failure.Message)
            : await _grid.PageAsync(OfferFileGrids.Records, _files.RecordGridRows(id), query, cancellationToken);

    public async Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetRecordValuesAsync(Guid id, GridValuesQuery query, CancellationToken cancellationToken) =>
        await FileExistsAsync(id, cancellationToken) is { } failure
            ? ServiceResult<IReadOnlyList<ColumnValueDto>>.NotFound(failure.Message)
            : await _grid.ValuesAsync(OfferFileGrids.Records, _files.RecordGridRows(id), query, cancellationToken);

    public async Task<ServiceResult<GridFile>> ExportRecordsAsync(Guid id, GridExportQuery query, CancellationToken cancellationToken) =>
        await FileExistsAsync(id, cancellationToken) is { } failure
            ? ServiceResult<GridFile>.NotFound(failure.Message)
            : await _grid.ExportAsync(OfferFileGrids.Records, _files.RecordGridRows(id), query, cancellationToken);

    public async Task<ServiceResult<GridResult<ConsoleOfferRowDto>>> GetOffersAsync(Guid id, GridQuery query, CancellationToken cancellationToken) =>
        await FileExistsAsync(id, cancellationToken) is { } failure
            ? ServiceResult<GridResult<ConsoleOfferRowDto>>.NotFound(failure.Message)
            : await _grid.PageAsync(OfferFileGrids.Offers, OffersOf(id), query, cancellationToken);

    public async Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetOfferValuesAsync(Guid id, GridValuesQuery query, CancellationToken cancellationToken) =>
        await FileExistsAsync(id, cancellationToken) is { } failure
            ? ServiceResult<IReadOnlyList<ColumnValueDto>>.NotFound(failure.Message)
            : await _grid.ValuesAsync(OfferFileGrids.Offers, OffersOf(id), query, cancellationToken);

    public async Task<ServiceResult<GridFile>> ExportOffersAsync(Guid id, GridExportQuery query, CancellationToken cancellationToken) =>
        await FileExistsAsync(id, cancellationToken) is { } failure
            ? ServiceResult<GridFile>.NotFound(failure.Message)
            : await _grid.ExportAsync(OfferFileGrids.Offers, OffersOf(id), query, cancellationToken);

    public async Task<ServiceResult<IReadOnlyList<AuditEntryDto>>> GetHistoryAsync(Guid id, CancellationToken cancellationToken) =>
        await FileExistsAsync(id, cancellationToken) is { } failure
            ? ServiceResult<IReadOnlyList<AuditEntryDto>>.NotFound(failure.Message)
            : ServiceResult<IReadOnlyList<AuditEntryDto>>.Ok(await _files.GetHistoryAsync(id, HistoryMax, cancellationToken));

    public Task<ServiceResult<OfferFileDetailDto>> ValidateAsync(Guid id, CancellationToken cancellationToken) =>
        RevalidateAsync(id, onlyFailed: false, cancellationToken);

    public Task<ServiceResult<OfferFileDetailDto>> ReprocessAsync(Guid id, CancellationToken cancellationToken) =>
        RevalidateAsync(id, onlyFailed: true, cancellationToken);

    public async Task<ServiceResult<OfferFileRecordDto>> FixRecordAsync(Guid recordId, FixRecordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Allowed())
        {
            return ServiceResult<OfferFileRecordDto>.Forbidden();
        }

        var record = await _files.FindRecordAsync(recordId, cancellationToken);
        if (record is null)
        {
            return ServiceResult<OfferFileRecordDto>.NotFound();
        }

        var file = record.OfferFile;
        if (IsClosed(file.Status))
        {
            return ServiceResult<OfferFileRecordDto>.Conflict(OfferFileErrorCodes.Published, "A published file cannot change. Upload a new version.");
        }

        if (file.Status != OfferFileStatus.Validated)
        {
            return ServiceResult<OfferFileRecordDto>.Conflict(OfferFileErrorCodes.NotValidated, "Validate the file first.");
        }

        if (!OfferFileValidator.IsFailed(record.Status) && record.Status != RecordStatus.Fixed)
        {
            return ServiceResult<OfferFileRecordDto>.Conflict(OfferFileErrorCodes.RecordNotFixable, "Only rows with errors can be fixed.");
        }

        var tooLong = (request.RawData ?? new Dictionary<string, string>())
            .Where(p => (p.Value?.Length ?? 0) > MaxFixValueLength)
            .ToDictionary(p => $"rawData.{p.Key}", _ => new[] { $"Enter {MaxFixValueLength} characters or fewer." });
        if (tooLong.Count > 0)
        {
            return ServiceResult<OfferFileRecordDto>.ValidationFailed(tooLong);
        }

        var termCode = await _files.GetTermCodeAsync(file.TermId, cancellationToken) ?? string.Empty;
        var lookups = await _files.GetLookupsAsync(termCode, cancellationToken);
        var fileRecords = await _files.GetRecordsAsync(file.Id, cancellationToken);
        var (_, mapping) = await OfferFileSourceAsync(cancellationToken);
        OfferFileValidator.FixRecord(file, record, fileRecords, request.RawData ?? new Dictionary<string, string>(), lookups, mapping.RequiredColumns);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var row = await _files.GetRecordRowAsync(record.Id, cancellationToken);
        var message = record.Status == RecordStatus.Fixed ? "The row is fixed." : "The row still has errors.";
        return ServiceResult<OfferFileRecordDto>.Ok(OfferFileGrids.ToRecord(row!), message);
    }

    public async Task<ServiceResult<PublishPreviewDto>> GetPublishPreviewAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!Allowed())
        {
            return ServiceResult<PublishPreviewDto>.Forbidden();
        }

        var file = await _files.FindAsync(id, cancellationToken);
        if (file is null)
        {
            return ServiceResult<PublishPreviewDto>.NotFound();
        }

        if (CheckPublishable(file) is { } problem)
        {
            return ServiceResult<PublishPreviewDto>.Conflict(problem.ErrorCode!, problem.Message);
        }

        var termCode = await _files.GetTermCodeAsync(file.TermId, cancellationToken) ?? string.Empty;
        var plan = OfferFilePublisher.Plan(
            await _files.GetRecordsAsync(file.Id, cancellationToken),
            await _files.GetLiveOffersAsync(file.TermId, cancellationToken),
            await _files.GetLookupsAsync(termCode, cancellationToken));
        var current = await _files.FindCurrentAsync(file.TermId, cancellationToken);
        return ServiceResult<PublishPreviewDto>.Ok(plan.ToPreview(current is not null && current.Id != file.Id ? current.Version : null));
    }

    public async Task<ServiceResult<OfferFileDetailDto>> PublishAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!Allowed())
        {
            return ServiceResult<OfferFileDetailDto>.Forbidden();
        }

        var file = await _files.FindAsync(id, cancellationToken);
        if (file is null)
        {
            return ServiceResult<OfferFileDetailDto>.NotFound();
        }

        if (CheckPublishable(file) is { } problem)
        {
            return ServiceResult<OfferFileDetailDto>.Conflict(problem.ErrorCode!, problem.Message);
        }

        var termCode = await _files.GetTermCodeAsync(file.TermId, cancellationToken) ?? string.Empty;
        var lookups = await _files.GetLookupsAsync(termCode, cancellationToken);
        var records = await _files.GetRecordsAsync(file.Id, cancellationToken);
        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // The filtered unique index allows one current file per term, so the previous one steps down first.
            var previous = await _files.FindCurrentAsync(file.TermId, ct);
            if (previous is not null && previous.Id != file.Id)
            {
                previous.IsCurrent = false;
                previous.Status = OfferFileStatus.Superseded;
                await _unitOfWork.SaveChangesAsync(ct);
            }

            var offers = await _files.GetLiveOffersForUpdateAsync(file.TermId, ct);
            var live = offers.Select(o => new LiveOffer(o.Id, o.StudentId, o.InstitutionId, o.Status)).ToList();
            var plan = OfferFilePublisher.Plan(records, live, lookups);
            var result = OfferFilePublisher.Apply(plan, file, offers.ToDictionary(o => o.Id), _clock.UtcNow);
            _files.AddOffers(result.Created);
            _files.RemoveAidItems(result.RemovedAid);
            await OpenErrorItemAsync(file, plan.FailedRows, result.ClaimedThatDiffer, ct);
            await _unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);
        return await DetailAsync(file.Id, cancellationToken);
    }

    /// <summary>One OfferFileError item per file for the rows still failing after publish (03-business-rules.md section 5 step 5).</summary>
    private async Task OpenErrorItemAsync(OfferFile file, IReadOnlyList<OfferFileRecord> failedRows, int claimedThatDiffer, CancellationToken cancellationToken)
    {
        if (failedRows.Count == 0
            || await _workItems.HasOpenItemAsync(WorkItemType.OfferFileError, WorkItemFactory.OfferFileRecordEntity, failedRows.Select(r => r.Id).ToList(), cancellationToken))
        {
            return;
        }

        var first = failedRows.OrderBy(r => r.RowNumber).First();
        var summary = WorkItemFactory.OfferFileErrorSummary(failedRows.Count, file.Version, first.RowNumber, claimedThatDiffer);
        await _workItemFactory.AddAsync(
            WorkItemType.OfferFileError, Priority.Normal, summary, first.StudentId, WorkItemFactory.OfferFileRecordEntity, first.Id, cancellationToken);
    }

    private async Task<ServiceResult<OfferFileDetailDto>> RevalidateAsync(Guid id, bool onlyFailed, CancellationToken cancellationToken)
    {
        if (!Allowed())
        {
            return ServiceResult<OfferFileDetailDto>.Forbidden();
        }

        var file = await _files.FindAsync(id, cancellationToken);
        if (file is null)
        {
            return ServiceResult<OfferFileDetailDto>.NotFound();
        }

        if (IsClosed(file.Status))
        {
            return ServiceResult<OfferFileDetailDto>.Conflict(OfferFileErrorCodes.Published, "A published file cannot change. Upload a new version.");
        }

        if (onlyFailed && file.Status != OfferFileStatus.Validated)
        {
            return ServiceResult<OfferFileDetailDto>.Conflict(OfferFileErrorCodes.NotValidated, "Validate the file first.");
        }

        var termCode = await _files.GetTermCodeAsync(file.TermId, cancellationToken) ?? string.Empty;
        var lookups = await _files.GetLookupsAsync(termCode, cancellationToken);
        var records = await _files.GetRecordsAsync(file.Id, cancellationToken);
        var (source, mapping) = await OfferFileSourceAsync(cancellationToken);
        var started = _clock.UtcNow;
        OfferFileValidator.ValidateFile(file, records, lookups, onlyFailed, started, mapping.RequiredColumns);

        // Each validation is a run of the offer file source, saved with the rows.
        if (source is not null)
        {
            var run = new DataSourceRun { DataSourceId = source.Id, StartedAt = started, TriggeredByUserName = _currentUser.UserName ?? _currentUser.ActorId };
            var outcome = new DataSourceRunOutcome(
                file.TotalRows, file.ValidRows, file.ErrorRows + file.DuplicateRows,
                RunSummary(file.FileName, file.Version, file.ValidRows, file.ErrorRows, file.DuplicateRows));
            DataSourceService.Close(source, run, outcome, _clock.UtcNow);
            _sources.AddRun(run);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await DetailAsync(file.Id, cancellationToken);
    }

    /// <summary>The message of an offer file run (validation, reprocess, and the seed's history).</summary>
    public static string RunSummary(string fileName, int version, int valid, int errors, int duplicates) =>
        string.Create(CultureInfo.InvariantCulture, $"{fileName} (version {version}): {valid} valid, {errors} with errors, {duplicates} duplicates.");

    /// <summary>The offer file data source (tracked, null when there is none) and how its mappings read an upload.</summary>
    private async Task<(DataSource? Source, OfferFileMapping Mapping)> OfferFileSourceAsync(CancellationToken cancellationToken)
    {
        var source = await _sources.FindOfferFileSourceAsync(cancellationToken);
        var mapping = source is null ? OfferFileMapping.Default : OfferFileMapping.FromSaved(await _sources.GetMappingsAsync(source.Id, cancellationToken));
        return (source, mapping);
    }

    private async Task<ServiceResult<OfferFileDetailDto>> DetailAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await _files.GetRowAsync(id, cancellationToken);
        if (row is null)
        {
            return ServiceResult<OfferFileDetailDto>.NotFound();
        }

        var changes = await _files.GetStatusChangesAsync(id, cancellationToken);
        string? By(OfferFileStatus status) =>
            changes.LastOrDefault(c => c.Status == status.ToString()) is { By: var by } && by.Length > 0 ? by : null;

        var timeline = new List<OfferFileTimelineStepDto> { new(StepReceived, row.ReceivedAt, row.UploadedBy) };
        timeline.Add(new OfferFileTimelineStepDto(StepValidated, row.ValidatedAt, row.ValidatedAt is null ? null : By(OfferFileStatus.Validated) ?? SystemActor));
        timeline.Add(new OfferFileTimelineStepDto(StepPublished, row.PublishedAt, row.PublishedAt is null ? null : By(OfferFileStatus.Published) ?? SystemActor));

        var basics = OfferFileGrids.ToFileRow(row);
        return ServiceResult<OfferFileDetailDto>.Ok(new OfferFileDetailDto
        {
            Id = basics.Id,
            FileName = basics.FileName,
            Version = basics.Version,
            Term = basics.Term,
            Status = basics.Status,
            IsCurrent = basics.IsCurrent,
            TotalRows = basics.TotalRows,
            ValidRows = basics.ValidRows,
            ErrorRows = basics.ErrorRows,
            DuplicateRows = basics.DuplicateRows,
            UploadedBy = basics.UploadedBy,
            ReceivedAt = basics.ReceivedAt,
            ValidatedAt = basics.ValidatedAt,
            PublishedAt = basics.PublishedAt,
            Timeline = timeline,
            OffersCreated = row.OffersCreated,
            OffersUpdated = row.OffersUpdated,
            OffersSuperseded = row.OffersSuperseded,
            Actions = ActionsFor(row),
        });
    }

    private static IReadOnlyList<ActionStateDto> ActionsFor(OfferFileGridSource file)
    {
        var closed = IsClosed(file.Status);
        var validated = file.Status == OfferFileStatus.Validated;
        const string ClosedReason = "A published file cannot change.";
        return
        [
            new(ActionValidate, !closed, closed ? ClosedReason : null),
            new(ActionReprocess, validated && file.ErrorRows + file.DuplicateRows > 0,
                closed ? ClosedReason : !validated ? "Validate the file first." : file.ErrorRows + file.DuplicateRows == 0 ? "No rows have errors." : null),
            new(ActionPublish, validated, closed ? ClosedReason : !validated ? "Validate the file first." : null),
        ];
    }

    private static ServiceResult? CheckPublishable(OfferFile file) =>
        IsClosed(file.Status) ? ServiceResult.Conflict(OfferFileErrorCodes.Published, "This file is already published or superseded.")
        : file.Status != OfferFileStatus.Validated ? ServiceResult.Conflict(OfferFileErrorCodes.NotValidated, "Validate the file before publishing it.")
        : null;

    /// <summary>Published and Superseded files never change again.</summary>
    private static bool IsClosed(OfferFileStatus status) => status is OfferFileStatus.Published or OfferFileStatus.Superseded;

    private IQueryable<ConsoleOfferGridSource> OffersOf(Guid fileId) => _files.OfferGridRows().Where(o => o.OfferFileId == fileId);

    private async Task<ServiceResult?> FileExistsAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!Allowed())
        {
            // The controllers' StaffOperator policy refuses everyone else first; this keeps the service safe on its own.
            return ServiceResult.NotFound();
        }

        return await _files.GetRowAsync(id, cancellationToken) is null ? ServiceResult.NotFound() : null;
    }

    private bool Allowed() => ConsoleCaller.IsStaffOperator(_currentUser);

    private static string Decode(MemoryStream buffer)
    {
        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        return encoding.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }
}
