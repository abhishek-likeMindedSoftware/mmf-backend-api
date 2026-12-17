using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Records;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Records;

/// <inheritdoc cref="IDocumentService"/>
public sealed class DocumentService : IDocumentService
{
    public const int MaxMegabytes = 10;
    private const long MaxBytes = MaxMegabytes * 1024L * 1024L;
    private static readonly string[] Allowed = ["pdf", "jpg", "jpeg", "png"];

    private readonly IRecordsRepository _records;
    private readonly ITaskService _tasks;
    private readonly IFileStorage _storage;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public DocumentService(IRecordsRepository records, ITaskService tasks, IFileStorage storage, IUnitOfWork unitOfWork, ICurrentUser currentUser, IClock clock)
    {
        _records = records;
        _tasks = tasks;
        _storage = storage;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<ServiceResult<DocumentsDto>> ListAsync(CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<DocumentsDto>.Forbidden();
        var docs = await _records.GetDocumentsAsync(studentId, cancellationToken);
        var requests = await _records.GetDocumentRequestsAsync(studentId, cancellationToken);

        StudentDocumentDto Map(StudentDocument d) => RecordMapper.Document(d, d.DocumentRequest?.Status == DocumentRequestStatus.Accepted);
        var requested = requests.Select(r => new DocumentRequestDto(
            r.Id, r.Institution?.ShortName ?? "DHE", r.Title, r.Instructions, r.DueDate, r.Status, r.ReturnReason,
            docs.Where(d => d.DocumentRequestId == r.Id).Select(Map).ToList())).ToList();
        var dto = new DocumentsDto(
            docs.Where(d => d.Category is DocumentCategory.OfferLetter or DocumentCategory.ClaimReceipt
                || (d.Category == DocumentCategory.Other && d.Source != ActorType.Student)).Select(Map).ToList(),
            requested,
            docs.Where(d => d.Source == ActorType.Student && d.DocumentRequestId is null).Select(Map).ToList(),
            new DocumentRulesDto(MaxMegabytes, Allowed));
        return ServiceResult<DocumentsDto>.Ok(dto);
    }

    public async Task<ServiceResult<StudentDocumentDto>> UploadAsync(string fileName, long length, Stream content, Guid? requestId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<StudentDocumentDto>.Forbidden();
        if (_currentUser.IsPreview) return ServiceResult<StudentDocumentDto>.Forbidden("Preview is read only.", ErrorCodes.PreviewReadOnly);

        var name = Path.GetFileName(fileName ?? string.Empty);
        var extension = Path.GetExtension(name).TrimStart('.').ToLowerInvariant();
        if (!Allowed.Contains(extension))
        {
            return ServiceResult<StudentDocumentDto>.Invalid(ErrorCodes.DocTypeNotAllowed, "Upload a PDF, JPG or PNG file.");
        }

        if (length > MaxBytes) return ServiceResult<StudentDocumentDto>.Invalid(ErrorCodes.DocTooLarge, $"A file can be at most {MaxMegabytes} MB.");

        // Read it once: the first bytes tell us what the file really is, whatever its name says.
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length > MaxBytes) return ServiceResult<StudentDocumentDto>.Invalid(ErrorCodes.DocTooLarge, $"A file can be at most {MaxMegabytes} MB.");
        if (!SignatureMatches(buffer.GetBuffer().AsSpan(0, (int)Math.Min(buffer.Length, 4)), extension))
        {
            return ServiceResult<StudentDocumentDto>.Invalid(ErrorCodes.DocSignatureMismatch, "That file is not really a " + extension.ToUpperInvariant() + ". Choose the original file.");
        }

        DocumentRequest? request = null;
        if (requestId is { } id)
        {
            request = await _records.FindDocumentRequestAsync(studentId, id, cancellationToken);
            if (request is null) return ServiceResult<StudentDocumentDto>.NotFound("We could not find that request.");
            if (request.Status == DocumentRequestStatus.Accepted) return ServiceResult<StudentDocumentDto>.Invalid(ErrorCodes.DocLocked, "This document was already accepted.");
        }

        buffer.Position = 0;
        var key = await _storage.SaveAsync($"documents-{studentId:N}", name, buffer, cancellationToken);
        var now = _clock.UtcNow;
        var document = new StudentDocument
        {
            StudentId = studentId, Category = request is null ? DocumentCategory.Other : DocumentCategory.Requested, DocumentRequestId = request?.Id,
            FileName = name, ContentType = ContentTypeOf(extension), SizeBytes = buffer.Length, StorageKey = key, Source = ActorType.Student, UploadedAt = now,
        };
        _records.AddDocument(document);
        if (request is not null)
        {
            request.Status = DocumentRequestStatus.Uploaded;
            request.ReturnReason = null;
        }

        _records.AddEvent(new ClaimEvent
        {
            StudentId = studentId, EventType = ClaimEventType.DocumentUploaded, Summary = $"You uploaded {name}.", ActorType = ActorType.Student, OccurredAt = now,
        });
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await _tasks.EnsureAsync(studentId, cancellationToken);
        return ServiceResult<StudentDocumentDto>.Ok(RecordMapper.Document(document, accepted: false));
    }

    public async Task<ServiceResult> DeleteAsync(Guid documentId, CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult.Forbidden();
        if (_currentUser.IsPreview) return ServiceResult.Forbidden("Preview is read only.", ErrorCodes.PreviewReadOnly);
        var document = await _records.FindDocumentAsync(studentId, documentId, cancellationToken);
        if (document is null) return ServiceResult.NotFound("We could not find that file.");
        if (document.Source != ActorType.Student || document.DocumentRequest?.Status == DocumentRequestStatus.Accepted)
        {
            return ServiceResult.Forbidden("This file cannot be removed.", ErrorCodes.DocLocked);
        }

        document.IsRemoved = true;
        if (document.DocumentRequest is { Status: DocumentRequestStatus.Uploaded } request)
        {
            var others = (await _records.GetDocumentsAsync(studentId, cancellationToken)).Any(d => d.DocumentRequestId == request.Id && d.Id != document.Id);
            if (!others) request.Status = DocumentRequestStatus.Requested;
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await _tasks.EnsureAsync(studentId, cancellationToken);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult<DocumentFileDto>> OpenAsync(Guid documentId, CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<DocumentFileDto>.Forbidden();
        var document = await _records.FindDocumentAsync(studentId, documentId, cancellationToken);
        if (document is null) return ServiceResult<DocumentFileDto>.NotFound("We could not find that file.");
        try
        {
            return ServiceResult<DocumentFileDto>.Ok(new DocumentFileDto(document.FileName, document.ContentType, await _storage.OpenReadAsync(document.StorageKey, cancellationToken)));
        }
        catch (FileNotFoundException)
        {
            return ServiceResult<DocumentFileDto>.NotFound("That file is no longer available.");
        }
    }

    public async Task<ServiceResult<FileLinkDto>> LinkAsync(Guid documentId, bool download, CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<FileLinkDto>.Forbidden();
        var document = await _records.FindDocumentAsync(studentId, documentId, cancellationToken);
        if (document is null) return ServiceResult<FileLinkDto>.NotFound("We could not find that file.");
        try
        {
            var url = await _storage.CreateReadUrlAsync(document.StorageKey, document.FileName, document.ContentType, cancellationToken, download);
            return ServiceResult<FileLinkDto>.Ok(new FileLinkDto(url?.AbsoluteUri, document.FileName));
        }
        catch (FileNotFoundException)
        {
            return ServiceResult<FileLinkDto>.NotFound("That file is no longer available.");
        }
    }

    /// <summary>The first bytes of a PDF, PNG or JPEG. A renamed file fails this check.</summary>
    internal static bool SignatureMatches(ReadOnlySpan<byte> b, string extension) => extension switch
    {
        "pdf" => b.Length >= 4 && b[0] == 0x25 && b[1] == 0x50 && b[2] == 0x44 && b[3] == 0x46,
        "png" => b.Length >= 4 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47,
        _ => b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF,
    };

    private static string ContentTypeOf(string extension) => extension switch
    {
        "pdf" => "application/pdf",
        "png" => "image/png",
        _ => "image/jpeg",
    };
}
