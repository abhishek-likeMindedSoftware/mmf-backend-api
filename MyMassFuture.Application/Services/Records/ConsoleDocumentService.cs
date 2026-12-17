using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Records;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Records;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Records;

/// <inheritdoc cref="IConsoleDocumentService"/>
public sealed class ConsoleDocumentService : IConsoleDocumentService
{
    public const string ActionAccept = "Accept";
    public const string ActionReturn = "Return";

    /// <summary>The audit action written each time staff open a student's file.</summary>
    public const string AuditOpened = "Document.Opened";

    private const int TitleMax = 150;
    private const int InstructionsMax = 500;

    /// <summary>The picker shows this many students at most; the search narrows it.</summary>
    private const int StudentOptionsMax = 50;
    private const int SearchMax = 100;
    private const string NoUpload = "The student has not uploaded a file for this request yet.";
    private const string AlreadyReviewed = "This request was already reviewed.";
    private const string ReadOnly = "Only a Program Administrator, an Operations Analyst or a college user can review documents.";

    /// <summary>
    /// The Document requests grid. <c>q</c> searches the student's name and SASID and the document title. Newest first.
    /// </summary>
    public static readonly GridDefinition<DocumentRequestGridSource, ConsoleDocumentRequestDto> Grid =
        new GridDefinition<DocumentRequestGridSource, ConsoleDocumentRequestDto>("document-requests", r => r.Id, r => ToDto(r, canReview: false))
            .Field("student.lastName", "Last name", r => r.StudentLastName)
            .Field("student.firstName", "First name", r => r.StudentFirstName)
            .Field("student.sasidLast4", "SASID (last 4)", r => r.SasidLast4)
            .Field("requestedBy", "Requested by", r => r.RequestedBy)
            .Field("title", "Document", r => r.Title)
            .Field("dueDate", "Due", r => r.DueDate)
            .Field("status", "Status", r => r.Status)
            .Field("uploadCount", "Uploads", r => r.UploadCount)
            .Field("requestedAt", "Requested", r => r.RequestedAt)
            .Field("reviewedBy", "Reviewed by", r => r.ReviewedBy)
            .Field("reviewedAt", "Reviewed", r => r.ReviewedAt)
            .Search(r => r.StudentLastName, r => r.StudentFirstName, r => r.StudentPreferredName, r => r.Sasid, r => r.Title)
            .SortBy("requestedAt", descending: true);

    private readonly IRecordsRepository _records;
    private readonly IFileStorage _storage;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly IClock _clock;
    private readonly IStudentEmails _emails;
    private readonly IGridService _grid;

    public ConsoleDocumentService(
        IRecordsRepository records,
        IFileStorage storage,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IAuditContext auditContext,
        IClock clock,
        IGridService grid,
        IStudentEmails emails)
    {
        _emails = emails;
        _records = records;
        _storage = storage;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _clock = clock;
        _grid = grid;
    }

    // ---------- the grid ----------

    public async Task<ServiceResult<GridResult<ConsoleDocumentRequestDto>>> GetPageAsync(GridQuery query, CancellationToken cancellationToken)
    {
        if (!CanRead()) return ServiceResult<GridResult<ConsoleDocumentRequestDto>>.Forbidden();
        var page = await _grid.PageAsync(Grid, Rows(), query, cancellationToken);
        if (!page.Success || !CanReview()) return page;

        // The grid maps rows without the caller; a reviewer sees Accept and Return on uploaded rows.
        var data = page.Data!;
        return ServiceResult<GridResult<ConsoleDocumentRequestDto>>.Ok(new GridResult<ConsoleDocumentRequestDto>
        {
            Items = data.Items.Select(r => r with { CanReview = r.Status == DocumentRequestStatus.Uploaded }).ToList(),
            Page = data.Page,
            PageSize = data.PageSize,
            TotalCount = data.TotalCount,
            Groups = data.Groups,
        });
    }

    public Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync(GridValuesQuery query, CancellationToken cancellationToken) =>
        CanRead()
            ? _grid.ValuesAsync(Grid, Rows(), query, cancellationToken)
            : Task.FromResult(ServiceResult<IReadOnlyList<ColumnValueDto>>.Forbidden());

    public Task<ServiceResult<GridFile>> ExportAsync(GridExportQuery query, CancellationToken cancellationToken) =>
        CanRead()
            ? _grid.ExportAsync(Grid, Rows(), query, cancellationToken)
            : Task.FromResult(ServiceResult<GridFile>.Forbidden());

    // ---------- one request ----------

    public async Task<ServiceResult<ConsoleDocumentRequestDetailDto>> GetAsync(Guid requestId, CancellationToken cancellationToken)
    {
        if (!CanRead()) return ServiceResult<ConsoleDocumentRequestDetailDto>.Forbidden();
        return await DetailAsync(requestId, cancellationToken) is { } detail ? ServiceResult<ConsoleDocumentRequestDetailDto>.Ok(detail) : NotFound();
    }

    public async Task<ServiceResult<IReadOnlyList<DocumentRequestStudentDto>>> GetStudentOptionsAsync(string? search, CancellationToken cancellationToken)
    {
        if (!CanReview()) return ServiceResult<IReadOnlyList<DocumentRequestStudentDto>>.Forbidden(ReadOnly);

        var scope = ConsoleCaller.InstitutionScope(_currentUser);
        var text = search?.Trim();
        if (text is { Length: > SearchMax }) text = text[..SearchMax];
        var students = await _records.GetDocumentRequestStudentsAsync(scope, text, StudentOptionsMax, cancellationToken);

        // A college is told the claim (it has no SASID for the student); DHE staff are told the last four digits of the SASID.
        var options = students.Select(s => new DocumentRequestStudentDto(
            s.Id,
            $"{s.PreferredName ?? s.FirstName} {s.LastName}",
            scope is null
                ? $"SASID ending {(s.Sasid.Length > 4 ? s.Sasid[^4..] : s.Sasid)}"
                : $"Claim {s.ClaimNumber}, {s.ClaimStatus}")).ToList();
        return ServiceResult<IReadOnlyList<DocumentRequestStudentDto>>.Ok(options);
    }

    public async Task<ServiceResult<ConsoleDocumentRequestDetailDto>> CreateAsync(CreateDocumentRequestRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanReview()) return ServiceResult<ConsoleDocumentRequestDetailDto>.Forbidden(ReadOnly);

        var errors = new Dictionary<string, string[]>();
        var title = request.Title?.Trim() ?? string.Empty;
        if (title.Length is 0 or > TitleMax) errors["title"] = [$"Name the document in up to {TitleMax} characters."];
        if ((request.Instructions?.Trim().Length ?? 0) > InstructionsMax) errors["instructions"] = [$"Keep the instructions under {InstructionsMax} characters."];
        if (request.DueDate is { } due && due < _clock.EasternToday) errors["dueDate"] = ["Pick a day that has not passed."];
        var sasid = new string((request.Sasid ?? string.Empty).Where(char.IsDigit).ToArray());
        if (request.StudentId is null && sasid.Length != 10) errors["sasid"] = ["Enter the student's 10-digit SASID."];
        if (errors.Count > 0) return ServiceResult<ConsoleDocumentRequestDetailDto>.ValidationFailed(errors);

        var student = request.StudentId is { } studentId
            ? await _records.FindStudentAsync(studentId, cancellationToken)
            : await _records.FindStudentBySasidAsync(sasid, cancellationToken);
        var scope = ConsoleCaller.InstitutionScope(_currentUser);
        // A college may only ask its own students: those it made an offer to. Same answer as "no such student", so it cannot be used to look people up.
        if (student is null || (scope is { } college && !await _records.HasOfferAtAsync(student.Id, college, cancellationToken)))
        {
            return ServiceResult<ConsoleDocumentRequestDetailDto>.NotFound(request.StudentId is null ? "We could not find a student with that SASID." : "We could not find that student.");
        }

        var document = new DocumentRequest
        {
            StudentId = student.Id, InstitutionId = scope, Title = title, Instructions = string.IsNullOrWhiteSpace(request.Instructions) ? null : request.Instructions.Trim(),
            DueDate = request.DueDate, Status = DocumentRequestStatus.Requested, RequestedAt = _clock.UtcNow,
        };
        _records.AddDocumentRequest(document);
        Notify(student.Id, "A document was requested", $"Please send: {title}.");
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await DetailAsync(document.Id, cancellationToken) is { } detail ? ServiceResult<ConsoleDocumentRequestDetailDto>.Ok(detail) : NotFound();
    }

    public async Task<ServiceResult<ConsoleDocumentRequestDetailDto>> AcceptAsync(Guid requestId, CancellationToken cancellationToken)
    {
        if (!CanRead()) return ServiceResult<ConsoleDocumentRequestDetailDto>.Forbidden();
        var request = await _records.FindDocumentRequestForStaffAsync(requestId, ConsoleCaller.InstitutionScope(_currentUser), cancellationToken);
        if (request is null) return NotFound();
        if (!CanReview()) return ServiceResult<ConsoleDocumentRequestDetailDto>.Forbidden(ReadOnly);
        if (request.Status != DocumentRequestStatus.Uploaded) return NotReviewable();

        Review(request, DocumentRequestStatus.Accepted, null);
        Notify(request.StudentId, "Your document was accepted", $"{request.Title} is all set.");
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await DetailAsync(request.Id, cancellationToken) is { } detail ? ServiceResult<ConsoleDocumentRequestDetailDto>.Ok(detail) : NotFound();
    }

    public async Task<ServiceResult<ConsoleDocumentRequestDetailDto>> ReturnAsync(Guid requestId, ReturnDocumentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanRead()) return ServiceResult<ConsoleDocumentRequestDetailDto>.Forbidden();
        var document = await _records.FindDocumentRequestForStaffAsync(requestId, ConsoleCaller.InstitutionScope(_currentUser), cancellationToken);
        if (document is null) return NotFound();
        if (!CanReview()) return ServiceResult<ConsoleDocumentRequestDetailDto>.Forbidden(ReadOnly);
        if (!ReasonRules.IsValid(request.Reason))
        {
            return ServiceResult<ConsoleDocumentRequestDetailDto>.Invalid(ErrorCodes.ReasonRequired, $"Give a reason in {ReasonRules.MinLength} to {ReasonRules.MaxLength} characters.");
        }

        if (document.Status != DocumentRequestStatus.Uploaded) return NotReviewable();

        var reason = request.Reason!.Trim();
        Review(document, DocumentRequestStatus.Returned, reason);
        Notify(document.StudentId, "A document needs another try", $"{document.Title}: {reason}");
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await _emails.NotifyAsync(document.StudentId, NotificationType.Document, EmailTemplateCodes.DocumentReturned, "/portal/checklist", cancellationToken);
        return await DetailAsync(document.Id, cancellationToken) is { } detail ? ServiceResult<ConsoleDocumentRequestDetailDto>.Ok(detail) : NotFound();
    }

    // ---------- files ----------

    public async Task<ServiceResult<DocumentFileDto>> OpenAsync(Guid requestId, CancellationToken cancellationToken)
    {
        if (!CanRead()) return ServiceResult<DocumentFileDto>.Forbidden();
        var request = await _records.FindDocumentRequestRowAsync(requestId, ConsoleCaller.InstitutionScope(_currentUser), cancellationToken);
        var file = request is null ? null : await _records.GetLatestUploadAsync(request.Id, cancellationToken);
        return file is null ? ServiceResult<DocumentFileDto>.NotFound("There is no file for this request yet.") : await ReadAsync(file, cancellationToken);
    }

    public async Task<ServiceResult<DocumentFileDto>> OpenDocumentAsync(Guid documentId, CancellationToken cancellationToken)
    {
        if (!CanRead()) return ServiceResult<DocumentFileDto>.Forbidden();
        var file = await _records.FindDocumentForStaffAsync(documentId, ConsoleCaller.InstitutionScope(_currentUser), cancellationToken);
        return file is null ? ServiceResult<DocumentFileDto>.NotFound("We could not find that file.") : await ReadAsync(file, cancellationToken);
    }

    public async Task<ServiceResult<FileLinkDto>> LinkDocumentAsync(Guid documentId, bool download, CancellationToken cancellationToken)
    {
        if (!CanRead()) return ServiceResult<FileLinkDto>.Forbidden();
        var file = await _records.FindDocumentForStaffAsync(documentId, ConsoleCaller.InstitutionScope(_currentUser), cancellationToken);
        if (file is null) return ServiceResult<FileLinkDto>.NotFound("We could not find that file.");

        Uri? url;
        try
        {
            url = await _storage.CreateReadUrlAsync(file.StorageKey, file.FileName, file.ContentType, cancellationToken, download);
        }
        catch (FileNotFoundException)
        {
            return ServiceResult<FileLinkDto>.NotFound("That file is no longer available.");
        }

        // Without a URL nothing was opened yet: the /file request that follows records it.
        if (url is not null)
        {
            _auditContext.AddAction(AuditOpened, nameof(StudentDocument), file.Id, newValue: file.FileName);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return ServiceResult<FileLinkDto>.Ok(new FileLinkDto(url?.AbsoluteUri, file.FileName));
    }

    // ---------- helpers ----------

    /// <summary>DHE staff (Read-only included) and college users may look.</summary>
    private bool CanRead() => ConsoleCaller.IsStaff(_currentUser) || _currentUser.IsInRole(RoleConstants.InstitutionUser);

    /// <summary>Program Administrators, Operations Analysts and college users ask, accept and send back.</summary>
    private bool CanReview() => ConsoleCaller.IsStaffOperator(_currentUser) || _currentUser.IsInRole(RoleConstants.InstitutionUser);

    /// <summary>Every request for DHE staff, only its own for a college.</summary>
    private IQueryable<DocumentRequestGridSource> Rows()
    {
        var rows = _records.DocumentRequestGridRows();
        return ConsoleCaller.InstitutionScope(_currentUser) is { } college ? rows.Where(r => r.InstitutionId == college) : rows;
    }

    private async Task<ConsoleDocumentRequestDetailDto?> DetailAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var row = await _records.FindDocumentRequestRowAsync(requestId, ConsoleCaller.InstitutionScope(_currentUser), cancellationToken);
        if (row is null) return null;

        var uploads = await _records.GetUploadsAsync(row.Id, cancellationToken);
        var accepted = row.Status == DocumentRequestStatus.Accepted;
        return new ConsoleDocumentRequestDetailDto(
            ToDto(row, CanReview()),
            uploads.Select(d => RecordMapper.Document(d, accepted) with { CanRemove = false }).ToList(),
            Actions(row));
    }

    private List<ActionStateDto> Actions(DocumentRequestGridSource row)
    {
        var refusal = !CanReview() ? ReadOnly
            : row.Status == DocumentRequestStatus.Uploaded ? null
            : row.Status is DocumentRequestStatus.Accepted ? AlreadyReviewed
            : NoUpload;
        return [new ActionStateDto(ActionAccept, refusal is null, refusal), new ActionStateDto(ActionReturn, refusal is null, refusal)];
    }

    private async Task<ServiceResult<DocumentFileDto>> ReadAsync(StudentDocument file, CancellationToken cancellationToken)
    {
        Stream content;
        try
        {
            content = await _storage.OpenReadAsync(file.StorageKey, cancellationToken);
        }
        catch (FileNotFoundException)
        {
            return ServiceResult<DocumentFileDto>.NotFound("That file is no longer available.");
        }

        // Who opened a student's file is part of the record.
        _auditContext.AddAction(AuditOpened, nameof(StudentDocument), file.Id, newValue: file.FileName);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<DocumentFileDto>.Ok(new DocumentFileDto(file.FileName, file.ContentType, content));
    }

    private static ServiceResult<ConsoleDocumentRequestDetailDto> NotFound() => ServiceResult<ConsoleDocumentRequestDetailDto>.NotFound("We could not find that request.");

    private static ServiceResult<ConsoleDocumentRequestDetailDto> NotReviewable() =>
        ServiceResult<ConsoleDocumentRequestDetailDto>.Conflict(ErrorCodes.DocLocked, "There is nothing to review: the student has not uploaded a file for this request, or it was already reviewed.");

    private void Review(DocumentRequest request, DocumentRequestStatus status, string? reason)
    {
        request.Status = status;
        request.ReturnReason = reason;
        request.ReviewedAt = _clock.UtcNow;
        request.ReviewedByUserName = _currentUser.UserName;
    }

    private void Notify(Guid studentId, string title, string body) =>
        _records.AddNotification(new Notification
        {
            StudentId = studentId, Type = NotificationType.Document, Channel = NotificationChannel.InApp, Title = title, Body = body,
            LinkUrl = "/portal/documents", Status = NotificationStatus.Sent, SentAt = _clock.UtcNow,
        });

    /// <summary>The row as staff see it; <paramref name="canReview"/> opens Accept and Return while a file waits for review.</summary>
    public static ConsoleDocumentRequestDto ToDto(DocumentRequestGridSource r, bool canReview) => new(
        r.Id, r.StudentId, $"{r.StudentPreferredName ?? r.StudentFirstName} {r.StudentLastName}", r.SasidLast4, r.Title, r.Instructions,
        r.RequestedBy, r.Status, r.DueDate, r.RequestedAt, r.ReturnReason, r.ReviewedBy, r.ReviewedAt, r.LatestFileName,
        canReview && r.Status == DocumentRequestStatus.Uploaded, r.UploadCount);
}
