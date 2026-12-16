using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.DocumentTemplates;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.DocumentTemplates;
using MyMassFuture.Shared.DTOs.Records;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.DocumentTemplates;

/// <inheritdoc cref="IDocumentTemplateService"/>
public sealed class DocumentTemplateService : IDocumentTemplateService
{
    public const string Extension = ".docx";
    public const string DocxContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
    public const string PdfContentType = "application/pdf";

    /// <summary>The largest DOCX accepted: 10 MB (DHE_CONSOLE_PLAN.md section 8.3).</summary>
    public const long MaxBytes = 10 * 1024 * 1024;

    /// <summary>The <c>DocumentTemplate.Title</c> and <c>FileName</c> column lengths.</summary>
    public const int MaxTitleLength = 150;
    public const int MaxFileNameLength = 200;

    /// <summary>The <see cref="IFileStorage"/> folder of the DOCX files.</summary>
    public const string StorageFolder = "document-templates";

    public const string ActionDownload = "Download";
    public const string ActionPreview = "Preview";
    public const string ActionPublish = "Publish";

    private const string SystemActor = "System";
    private const string NotReadableMessage = "The file is not a readable Word document (.docx).";

    /// <summary>A .docx is a ZIP package, which starts with the local file header "PK\x03\x04".</summary>
    private static readonly byte[] ZipSignature = [0x50, 0x4B, 0x03, 0x04];

    private readonly IDocumentTemplateRepository _templates;
    private readonly IMergeSourceRepository _mergeSources;
    private readonly IReferenceRepository _reference;
    private readonly IDocumentRenderer _renderer;
    private readonly IFileStorage _storage;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly AppLinkSettings _links;
    private readonly ILogger<DocumentTemplateService> _logger;

    public DocumentTemplateService(
        IDocumentTemplateRepository templates,
        IMergeSourceRepository mergeSources,
        IReferenceRepository reference,
        IDocumentRenderer renderer,
        IFileStorage storage,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IClock clock,
        IOptions<AppLinkSettings> linkOptions,
        ILogger<DocumentTemplateService> logger)
    {
        _templates = templates;
        _mergeSources = mergeSources;
        _reference = reference;
        _renderer = renderer;
        _storage = storage;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
        _links = linkOptions.Value;
        _logger = logger;
    }

    public async Task<ServiceResult<IReadOnlyList<DocumentTemplateDto>>> GetTemplatesAsync(CancellationToken cancellationToken)
    {
        if (!ConsoleCaller.IsStaff(_currentUser))
        {
            return ServiceResult<IReadOnlyList<DocumentTemplateDto>>.Forbidden();
        }

        var rows = await _templates.ListAsync(cancellationToken);
        return ServiceResult<IReadOnlyList<DocumentTemplateDto>>.Ok(rows.Select(ToDto).ToList());
    }

    public async Task<ServiceResult<IReadOnlyList<MergeFieldsDto>>> GetMergeFieldsAsync(CancellationToken cancellationToken)
    {
        if (!ConsoleCaller.IsStaff(_currentUser))
        {
            return ServiceResult<IReadOnlyList<MergeFieldsDto>>.Forbidden();
        }

        // The panel is language neutral, so its samples are written in English.
        var context = await PreviewContextAsync(language: null, cancellationToken);
        var result = DocumentTemplateCodes.All
            .Select(code => new MergeFieldsDto(
                code,
                DocumentMergeFields.For(code)
                    .Select(f => new MergeFieldDto(DocumentPlaceholders.Bracketed(f.Name), f.Description, f.Value(context) ?? f.Example))
                    .ToList()))
            .ToList();
        return ServiceResult<IReadOnlyList<MergeFieldsDto>>.Ok(result);
    }

    public async Task<ServiceResult<DocumentTemplateDto>> UploadAsync(DocumentTemplateUpload upload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(upload);
        if (!ConsoleCaller.IsAdministrator(_currentUser))
        {
            return ServiceResult<DocumentTemplateDto>.Forbidden();
        }

        var fileName = Path.GetFileName(upload.FileName ?? string.Empty).Trim();
        if (fileName.Length == 0 || !string.Equals(Path.GetExtension(fileName), Extension, StringComparison.OrdinalIgnoreCase))
        {
            return ServiceResult<DocumentTemplateDto>.Invalid(DocumentTemplateErrorCodes.NotDocx, "Upload a Word file (.docx).");
        }

        if (upload.Length > MaxBytes)
        {
            return TooLarge();
        }

        var code = upload.Code?.Trim() ?? string.Empty;
        var language = upload.Language?.Trim().ToLowerInvariant() ?? string.Empty;
        var title = upload.Title?.Trim() ?? string.Empty;
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!DocumentTemplateCodes.IsKnown(code))
        {
            errors["code"] = ["Choose a template code from the list."];
        }

        if (!await IsLanguageAsync(language, cancellationToken))
        {
            errors["language"] = ["Choose a language from the list."];
        }

        if (title.Length == 0 || title.Length > MaxTitleLength)
        {
            errors["title"] = [$"Enter a title of 1 to {MaxTitleLength} characters."];
        }

        if (fileName.Length > MaxFileNameLength)
        {
            errors["file"] = [$"The file name must be {MaxFileNameLength} characters or fewer."];
        }

        if (errors.Count > 0)
        {
            return ServiceResult<DocumentTemplateDto>.ValidationFailed(errors);
        }

        // Read at most one byte past the limit, so a stream longer than its declared length is still refused.
        using var buffer = new MemoryStream();
        await StreamLimits.CopyLimitedAsync(upload.Content, buffer, MaxBytes + 1, cancellationToken);
        if (buffer.Length > MaxBytes)
        {
            return TooLarge();
        }

        if (!IsZip(buffer))
        {
            return ServiceResult<DocumentTemplateDto>.Invalid(DocumentTemplateErrorCodes.NotDocx, NotReadableMessage);
        }

        IReadOnlyList<string> placeholders;
        try
        {
            placeholders = DocumentPlaceholders.NamesIn(await _renderer.ExtractTextAsync(buffer.ToArray(), cancellationToken));
        }
        catch (DocumentRenderException ex)
        {
            _logger.LogInformation(ex, "An uploaded document template ({FileName}) is not a readable Word document.", fileName);
            return ServiceResult<DocumentTemplateDto>.Invalid(DocumentTemplateErrorCodes.NotDocx, NotReadableMessage);
        }

        buffer.Position = 0;
        var storageKey = await _storage.SaveAsync(StorageFolder, fileName, buffer, cancellationToken);
        var template = new DocumentTemplate
        {
            Id = Guid.NewGuid(),
            Code = code,
            Language = language,
            Title = title,
            FileName = fileName,
            StorageKey = storageKey,
            PlaceholdersJson = JsonSerializer.Serialize(placeholders),
            Status = PublishStatus.Draft,
        };

        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // One Draft per code and language (filtered unique index): a new upload replaces it and keeps its version number.
            var draft = await _templates.FindByStatusAsync(code, language, PublishStatus.Draft, ct);
            if (draft is not null)
            {
                template.Version = draft.Version;
                _templates.Remove(draft);
                await _unitOfWork.SaveChangesAsync(ct);
            }
            else
            {
                template.Version = await _templates.NextVersionAsync(code, language, ct);
            }

            _templates.Add(template);
            await _unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);

        var row = await _templates.GetRowAsync(template.Id, cancellationToken);
        var message = $"Version {template.Version} was uploaded as a draft.";
        return ServiceResult<DocumentTemplateDto>.Ok(ToDto(row!), message);
    }

    public async Task<ServiceResult<GridFile>> GetFileAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!ConsoleCaller.IsStaff(_currentUser))
        {
            return ServiceResult<GridFile>.Forbidden();
        }

        var template = await _templates.GetRowAsync(id, cancellationToken);
        if (template is null)
        {
            return ServiceResult<GridFile>.NotFound();
        }

        return ServiceResult<GridFile>.Ok(new GridFile(template.FileName, DocxContentType, await ReadAsync(template.StorageKey, cancellationToken)));
    }

    public async Task<ServiceResult<FileLinkDto>> GetFileLinkAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!ConsoleCaller.IsStaff(_currentUser))
        {
            return ServiceResult<FileLinkDto>.Forbidden();
        }

        var template = await _templates.GetRowAsync(id, cancellationToken);
        if (template is null)
        {
            return ServiceResult<FileLinkDto>.NotFound();
        }

        try
        {
            var url = await _storage.CreateReadUrlAsync(template.StorageKey, template.FileName, DocxContentType, cancellationToken);
            return ServiceResult<FileLinkDto>.Ok(new FileLinkDto(url?.AbsoluteUri, template.FileName));
        }
        catch (FileNotFoundException)
        {
            return ServiceResult<FileLinkDto>.NotFound("That file is no longer available.");
        }
    }

    public async Task<ServiceResult<GridFile>> GetPreviewAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!ConsoleCaller.IsStaff(_currentUser))
        {
            return ServiceResult<GridFile>.Forbidden();
        }

        var template = await _templates.GetRowAsync(id, cancellationToken);
        if (template is null)
        {
            return ServiceResult<GridFile>.NotFound();
        }

        var docx = await ReadAsync(template.StorageKey, cancellationToken);
        var values = DocumentMergeFields.Values(template.Code, await PreviewContextAsync(template.Language, cancellationToken));
        byte[] pdf;
        try
        {
            pdf = await _renderer.RenderPdfAsync(docx, values, cancellationToken);
        }
        catch (DocumentRenderException ex)
        {
            _logger.LogWarning(ex, "The PDF preview of document template {TemplateId} ({Code} {Language} v{Version}) failed.",
                template.Id, template.Code, template.Language, template.Version);
            return ServiceResult<GridFile>.Invalid(DocumentTemplateErrorCodes.RenderFailed, "We could not create the PDF preview.");
        }

        var name = $"{template.Code}-{template.Language}-v{template.Version}-preview.pdf";
        return ServiceResult<GridFile>.Ok(new GridFile(name, PdfContentType, pdf));
    }

    public async Task<ServiceResult<DocumentTemplateDto>> PublishAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!ConsoleCaller.IsAdministrator(_currentUser))
        {
            return ServiceResult<DocumentTemplateDto>.Forbidden();
        }

        var template = await _templates.FindAsync(id, cancellationToken);
        if (template is null)
        {
            return ServiceResult<DocumentTemplateDto>.NotFound();
        }

        if (template.Status != PublishStatus.Draft)
        {
            return ServiceResult<DocumentTemplateDto>.Conflict(DocumentTemplateErrorCodes.NotDraft, "Only a draft can be published.");
        }

        var unknown = DocumentMergeFields.Unknown(template.Code, ReadPlaceholders(template.PlaceholdersJson));
        if (unknown.Count > 0)
        {
            return ServiceResult<DocumentTemplateDto>.Invalid(
                DocumentTemplateErrorCodes.UnknownPlaceholder,
                "The template has placeholders that do not exist. Fix them in Word and upload again.",
                new { unknownPlaceholders = unknown.Select(DocumentPlaceholders.Bracketed).ToList() });
        }

        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // One Published version per code and language (filtered unique index), so the previous one is retired first.
            var previous = await _templates.FindByStatusAsync(template.Code, template.Language, PublishStatus.Published, ct);
            if (previous is not null)
            {
                previous.Status = PublishStatus.Retired;
                await _unitOfWork.SaveChangesAsync(ct);
            }

            template.Status = PublishStatus.Published;
            template.PublishedAt = _clock.UtcNow;
            template.PublishedByUserName = _currentUser.UserName;
            await _unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);

        var row = await _templates.GetRowAsync(template.Id, cancellationToken);
        return ServiceResult<DocumentTemplateDto>.Ok(ToDto(row!), $"Version {template.Version} is published.");
    }

    /// <summary>The placeholder names stored at upload.</summary>
    public static IReadOnlyList<string> ReadPlaceholders(string? json) =>
        string.IsNullOrWhiteSpace(json) ? [] : JsonSerializer.Deserialize<List<string>>(json) ?? [];

    private DocumentTemplateDto ToDto(DocumentTemplateRow row)
    {
        var unknown = DocumentMergeFields.Unknown(row.Code, ReadPlaceholders(row.PlaceholdersJson)).Select(DocumentPlaceholders.Bracketed).ToList();
        return new DocumentTemplateDto(
            row.Id,
            row.Code,
            row.Language,
            row.Title,
            row.FileName,
            row.Version,
            row.Status,
            row.UploadedAt,
            row.UploadedBy ?? SystemActor,
            row.PublishedAt,
            row.PublishedBy,
            unknown,
            ActionsFor(row.Status, unknown));
    }

    private IReadOnlyList<ActionStateDto> ActionsFor(PublishStatus status, IReadOnlyList<string> unknown)
    {
        string? publishBlocked =
            !ConsoleCaller.IsAdministrator(_currentUser) ? "Only Program Administrators publish templates."
            : status != PublishStatus.Draft ? "Only a draft can be published."
            : unknown.Count > 0 ? $"The template has placeholders that do not exist: {string.Join(", ", unknown)}."
            : null;
        return
        [
            new(ActionDownload, true, null),
            new(ActionPreview, true, null),
            new(ActionPublish, publishBlocked is null, publishBlocked),
        ];
    }

    /// <summary>The preview persona's data (<see cref="PreviewPersona"/>), written in <paramref name="language"/>.</summary>
    private async Task<DocumentMergeContext> PreviewContextAsync(string? language, CancellationToken cancellationToken) =>
        new(await _mergeSources.GetPreviewSourceAsync(cancellationToken), _links.PortalUrl, language);

    private async Task<bool> IsLanguageAsync(string language, CancellationToken cancellationToken)
    {
        if (language.Length == 0)
        {
            return false;
        }

        var categories = await _reference.GetChoiceCategoriesAsync(cancellationToken);
        var languages = categories.FirstOrDefault(c => c.Code == LookupCategories.Language)?.Choices ?? [];
        return languages.Any(c => c.Code == language);
    }

    private async Task<byte[]> ReadAsync(string key, CancellationToken cancellationToken)
    {
        await using var stream = await _storage.OpenReadAsync(key, cancellationToken);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }

    private static bool IsZip(MemoryStream buffer) =>
        buffer.Length >= ZipSignature.Length && buffer.GetBuffer().AsSpan(0, ZipSignature.Length).SequenceEqual(ZipSignature);

    private static ServiceResult<DocumentTemplateDto> TooLarge() =>
        ServiceResult<DocumentTemplateDto>.Invalid(DocumentTemplateErrorCodes.TooLarge, $"The file is larger than {MaxBytes / (1024 * 1024)} MB.");
}
