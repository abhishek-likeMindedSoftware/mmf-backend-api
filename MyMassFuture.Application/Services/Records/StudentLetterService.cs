using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Merge;
using MyMassFuture.Application.Services.DocumentTemplates;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.DTOs.Records;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Records;

/// <inheritdoc cref="IStudentLetterService"/>
public sealed class StudentLetterService : IStudentLetterService
{
    public const string AuditGenerated = "Document.Generated";

    private const string FallbackLanguage = "en";
    private const string PdfContentType = "application/pdf";

    private readonly IMergeSourceRepository _mergeSources;
    private readonly IDocumentTemplateRepository _templates;
    private readonly IRecordsRepository _records;
    private readonly IDocumentRenderer _renderer;
    private readonly IFileStorage _storage;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IAuditContext _auditContext;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly AppLinkSettings _links;
    private readonly ILogger<StudentLetterService> _logger;

    public StudentLetterService(
        IMergeSourceRepository mergeSources,
        IDocumentTemplateRepository templates,
        IRecordsRepository records,
        IDocumentRenderer renderer,
        IFileStorage storage,
        IUnitOfWork unitOfWork,
        IAuditContext auditContext,
        ICurrentUser currentUser,
        IClock clock,
        IOptions<AppLinkSettings> linkOptions,
        ILogger<StudentLetterService> logger)
    {
        _mergeSources = mergeSources;
        _templates = templates;
        _records = records;
        _renderer = renderer;
        _storage = storage;
        _unitOfWork = unitOfWork;
        _auditContext = auditContext;
        _currentUser = currentUser;
        _clock = clock;
        _links = linkOptions.Value;
        _logger = logger;
    }

    public async Task<ServiceResult<IReadOnlyList<LetterDto>>> ListAsync(CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<IReadOnlyList<LetterDto>>.Forbidden();

        var subjects = await _mergeSources.GetLetterSubjectsAsync(studentId, cancellationToken);
        var letters = new List<LetterDto>();
        var templates = new Dictionary<string, DocumentTemplate?>(StringComparer.Ordinal);
        foreach (var (code, sourceId, subject) in Options(subjects))
        {
            if (!templates.TryGetValue(code, out var template))
            {
                templates[code] = template = await TemplateAsync(code, subjects.Language, cancellationToken);
            }

            if (template is not null) letters.Add(new LetterDto(code, sourceId, template.Title, subject));
        }

        return ServiceResult<IReadOnlyList<LetterDto>>.Ok(letters);
    }

    public async Task<ServiceResult<StudentDocumentDto>> GenerateAsync(GenerateLetterRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<StudentDocumentDto>.Forbidden();
        if (_currentUser.IsPreview) return ServiceResult<StudentDocumentDto>.Forbidden("Preview is read only.", ErrorCodes.PreviewReadOnly);

        // Only a letter on the student's own list: anything else is not found, whoever it belongs to.
        var subjects = await _mergeSources.GetLetterSubjectsAsync(studentId, cancellationToken);
        var option = Options(subjects).FirstOrDefault(o => o.Code == request.Code && o.SourceId == request.SourceId);
        var template = option.Code is null ? null : await TemplateAsync(option.Code, subjects.Language, cancellationToken);
        if (template is null) return NotAvailable();

        var aboutOffer = option.Code == DocumentTemplateCodes.OfferLetter;
        var source = await _mergeSources.GetForStudentAsync(
            studentId, aboutOffer ? null : option.SourceId, aboutOffer ? option.SourceId : null, cancellationToken);
        if (source is null) return NotAvailable();

        byte[] pdf;
        try
        {
            using var docx = new MemoryStream();
            await using (var stored = await _storage.OpenReadAsync(template.StorageKey, cancellationToken))
            {
                await stored.CopyToAsync(docx, cancellationToken);
            }

            var values = DocumentMergeFields.LetterValues(option.Code!, new DocumentMergeContext(source, _links.PortalUrl, template.Language));
            pdf = await _renderer.RenderPdfAsync(docx.ToArray(), values, cancellationToken);
        }
        catch (Exception ex) when (ex is DocumentRenderException or FileNotFoundException)
        {
            _logger.LogWarning(ex, "A {Code} letter could not be created from document template {TemplateId}.", option.Code, template.Id);
            return ServiceResult<StudentDocumentDto>.Invalid(DocumentTemplateErrorCodes.RenderFailed, "We could not create the letter. Try again later.");
        }

        var fileName = FileName(option.Code!, option.Subject);
        using var content = new MemoryStream(pdf);
        var key = await _storage.SaveAsync($"documents-{studentId:N}", fileName, content, cancellationToken);

        // The new copy replaces the last one of the same letter.
        var previous = (await _records.GetDocumentsAsync(studentId, cancellationToken))
            .Where(d => d.Source == ActorType.System && d.FileName == fileName);
        foreach (var old in previous)
        {
            var tracked = await _records.FindDocumentAsync(studentId, old.Id, cancellationToken);
            if (tracked is not null) tracked.IsRemoved = true;
        }

        var document = new StudentDocument
        {
            Id = Guid.NewGuid(), StudentId = studentId, Category = CategoryOf(option.Code!), FileName = fileName, ContentType = PdfContentType,
            SizeBytes = pdf.Length, StorageKey = key, Source = ActorType.System, UploadedAt = _clock.UtcNow,
        };
        _records.AddDocument(document);
        _auditContext.AddAction(AuditGenerated, nameof(StudentDocument), document.Id, newValue: fileName);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<StudentDocumentDto>.Ok(RecordMapper.Document(document, accepted: false));
    }

    /// <summary>Which letters fit the student's claims and offers, before asking which templates are published.</summary>
    private static IEnumerable<(string Code, Guid SourceId, string Subject)> Options(LetterSubjects subjects)
    {
        foreach (var claim in subjects.Claims)
        {
            var subject = $"{claim.Institution} ({claim.ClaimNumber})";
            yield return (DocumentTemplateCodes.ClaimReceipt, claim.Id, subject);
            if (claim.Status == ClaimStatus.Withdrawn) yield return (DocumentTemplateCodes.WithdrawalConfirmation, claim.Id, subject);
        }

        foreach (var offer in subjects.Offers)
        {
            yield return (DocumentTemplateCodes.OfferLetter, offer.Id, offer.Program is null ? offer.Institution : $"{offer.Institution}, {offer.Program}");
        }
    }

    /// <summary>The published template in the student's language, else the English one.</summary>
    private async Task<DocumentTemplate?> TemplateAsync(string code, string language, CancellationToken cancellationToken) =>
        await _templates.FindByStatusAsync(code, language, PublishStatus.Published, cancellationToken)
        ?? (language == FallbackLanguage ? null : await _templates.FindByStatusAsync(code, FallbackLanguage, PublishStatus.Published, cancellationToken));

    private static DocumentCategory CategoryOf(string code) => code switch
    {
        DocumentTemplateCodes.OfferLetter => DocumentCategory.OfferLetter,
        DocumentTemplateCodes.ClaimReceipt => DocumentCategory.ClaimReceipt,
        _ => DocumentCategory.Other,
    };

    private static string FileName(string code, string subject) =>
        $"{code.Replace('_', '-')} - {string.Concat(subject.Split(Path.GetInvalidFileNameChars()))}.pdf";

    private static ServiceResult<StudentDocumentDto> NotAvailable() =>
        ServiceResult<StudentDocumentDto>.NotFound("That letter is not available.");
}
