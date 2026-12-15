using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Records;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Records;

/// <inheritdoc cref="IConsoleDocumentService"/>
public sealed class ConsoleDocumentService : IConsoleDocumentService
{
    private const int TitleMax = 150;
    private const int InstructionsMax = 500;

    private readonly IRecordsRepository _records;
    private readonly IFileStorage _storage;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public ConsoleDocumentService(IRecordsRepository records, IFileStorage storage, IUnitOfWork unitOfWork, ICurrentUser currentUser, IClock clock)
    {
        _records = records;
        _storage = storage;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<ServiceResult<IReadOnlyList<ConsoleDocumentRequestDto>>> ListAsync(CancellationToken cancellationToken)
    {
        if (!Allowed()) return ServiceResult<IReadOnlyList<ConsoleDocumentRequestDto>>.Forbidden();
        var requests = await _records.GetDocumentRequestsForStaffAsync(ConsoleCaller.InstitutionScope(_currentUser), cancellationToken);
        var files = await _records.GetLatestUploadNamesAsync(requests.Select(r => r.Id).ToList(), cancellationToken);
        return ServiceResult<IReadOnlyList<ConsoleDocumentRequestDto>>.Ok(requests.Select(r => ToDto(r, files.GetValueOrDefault(r.Id))).ToList());
    }

    public async Task<ServiceResult<ConsoleDocumentRequestDto>> CreateAsync(CreateDocumentRequestRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Allowed()) return ServiceResult<ConsoleDocumentRequestDto>.Forbidden();

        var errors = new Dictionary<string, string[]>();
        var title = request.Title?.Trim() ?? string.Empty;
        if (title.Length is 0 or > TitleMax) errors["title"] = [$"Name the document in up to {TitleMax} characters."];
        if ((request.Instructions?.Trim().Length ?? 0) > InstructionsMax) errors["instructions"] = [$"Keep the instructions under {InstructionsMax} characters."];
        if (request.DueDate is { } due && due < _clock.EasternToday) errors["dueDate"] = ["Pick a day that has not passed."];
        var sasid = new string((request.Sasid ?? string.Empty).Where(char.IsDigit).ToArray());
        if (sasid.Length != 10) errors["sasid"] = ["Enter the student's 10-digit SASID."];
        if (errors.Count > 0) return ServiceResult<ConsoleDocumentRequestDto>.ValidationFailed(errors);

        var student = await _records.FindStudentBySasidAsync(sasid, cancellationToken);
        var scope = ConsoleCaller.InstitutionScope(_currentUser);
        // A college may only ask its own students: those it made an offer to. Same answer as "no such student", so it cannot be used to look people up.
        if (student is null || (scope is { } college && !await _records.HasOfferAtAsync(student.Id, college, cancellationToken)))
        {
            return ServiceResult<ConsoleDocumentRequestDto>.NotFound("We could not find a student with that SASID.");
        }

        var now = _clock.UtcNow;
        var document = new DocumentRequest
        {
            StudentId = student.Id, InstitutionId = scope, Title = title, Instructions = string.IsNullOrWhiteSpace(request.Instructions) ? null : request.Instructions.Trim(),
            DueDate = request.DueDate, Status = DocumentRequestStatus.Requested, RequestedAt = now,
        };
        _records.AddDocumentRequest(document);
        Notify(student.Id, "A document was requested", $"Please send: {title}.");
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        document.Student = student;
        document.Institution = scope is { } id ? await _records.FindInstitutionAsync(id, cancellationToken) : null;
        return ServiceResult<ConsoleDocumentRequestDto>.Ok(ToDto(document, null));
    }

    public async Task<ServiceResult<ConsoleDocumentRequestDto>> AcceptAsync(Guid requestId, CancellationToken cancellationToken)
    {
        if (!Allowed()) return ServiceResult<ConsoleDocumentRequestDto>.Forbidden();
        var request = await _records.FindDocumentRequestForStaffAsync(requestId, ConsoleCaller.InstitutionScope(_currentUser), cancellationToken);
        if (request is null) return NotFound();
        if (request.Status != DocumentRequestStatus.Uploaded) return NotReviewable();

        Review(request, DocumentRequestStatus.Accepted, null);
        Notify(request.StudentId, "Your document was accepted", $"{request.Title} is all set.");
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<ConsoleDocumentRequestDto>.Ok(ToDto(request, (await _records.GetLatestUploadAsync(request.Id, cancellationToken))?.FileName));
    }

    public async Task<ServiceResult<ConsoleDocumentRequestDto>> ReturnAsync(Guid requestId, ReturnDocumentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Allowed()) return ServiceResult<ConsoleDocumentRequestDto>.Forbidden();
        if (!ReasonRules.IsValid(request.Reason))
        {
            return ServiceResult<ConsoleDocumentRequestDto>.Invalid(ErrorCodes.ReasonRequired, $"Give a reason in {ReasonRules.MinLength} to {ReasonRules.MaxLength} characters.");
        }

        var document = await _records.FindDocumentRequestForStaffAsync(requestId, ConsoleCaller.InstitutionScope(_currentUser), cancellationToken);
        if (document is null) return NotFound();
        if (document.Status != DocumentRequestStatus.Uploaded) return NotReviewable();

        Review(document, DocumentRequestStatus.Returned, request.Reason!.Trim());
        Notify(document.StudentId, "A document needs another try", $"{document.Title}: {request.Reason!.Trim()}");
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<ConsoleDocumentRequestDto>.Ok(ToDto(document, (await _records.GetLatestUploadAsync(document.Id, cancellationToken))?.FileName));
    }

    public async Task<ServiceResult<DocumentFileDto>> OpenAsync(Guid requestId, CancellationToken cancellationToken)
    {
        if (!Allowed()) return ServiceResult<DocumentFileDto>.Forbidden();
        var request = await _records.FindDocumentRequestForStaffAsync(requestId, ConsoleCaller.InstitutionScope(_currentUser), cancellationToken);
        var file = request is null ? null : await _records.GetLatestUploadAsync(request.Id, cancellationToken);
        if (file is null) return ServiceResult<DocumentFileDto>.NotFound("There is no file for this request yet.");
        try
        {
            return ServiceResult<DocumentFileDto>.Ok(new DocumentFileDto(file.FileName, file.ContentType, await _storage.OpenReadAsync(file.StorageKey, cancellationToken)));
        }
        catch (FileNotFoundException)
        {
            return ServiceResult<DocumentFileDto>.NotFound("That file is no longer available.");
        }
    }

    // ---------- helpers ----------

    private bool Allowed() => ConsoleCaller.IsStaff(_currentUser) || _currentUser.IsInRole(RoleConstants.InstitutionUser);

    private static ServiceResult<ConsoleDocumentRequestDto> NotFound() => ServiceResult<ConsoleDocumentRequestDto>.NotFound("We could not find that request.");

    private static ServiceResult<ConsoleDocumentRequestDto> NotReviewable() =>
        ServiceResult<ConsoleDocumentRequestDto>.Conflict(ErrorCodes.DocLocked, "There is nothing to review: the student has not uploaded a file for this request, or it was already reviewed.");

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

    private static ConsoleDocumentRequestDto ToDto(DocumentRequest r, string? file) => new(
        r.Id, r.StudentId, $"{r.Student.FirstName} {r.Student.LastName}", r.Student.Sasid.Length <= 4 ? r.Student.Sasid : r.Student.Sasid[^4..], r.Title, r.Instructions,
        r.Institution?.ShortName ?? "DHE", r.Status, r.DueDate, r.RequestedAt, r.ReturnReason, r.ReviewedByUserName, r.ReviewedAt, file, r.Status == DocumentRequestStatus.Uploaded);
}
