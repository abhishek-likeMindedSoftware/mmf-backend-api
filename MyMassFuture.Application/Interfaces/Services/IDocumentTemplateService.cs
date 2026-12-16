using MyMassFuture.Application.Models.DocumentTemplates;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.DocumentTemplates;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// The console's DOCX document templates (DHE_CONSOLE_PLAN.md section 8.3 "Document templates", MASTER_PLAN.md section 10.1):
/// DHE staff read, download and preview them; Program Administrators upload new drafts and publish them.
/// </summary>
public interface IDocumentTemplateService
{
    Task<ServiceResult<IReadOnlyList<DocumentTemplateDto>>> GetTemplatesAsync(CancellationToken cancellationToken);

    /// <summary>The allowed placeholders of every template code, with descriptions and Maya Santos's values.</summary>
    Task<ServiceResult<IReadOnlyList<MergeFieldsDto>>> GetMergeFieldsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Stores a DOCX as the Draft of its code and language (TEMPLATE_NOT_DOCX, TEMPLATE_TOO_LARGE). An existing Draft of the same
    /// code and language is replaced, keeping its version number.
    /// </summary>
    Task<ServiceResult<DocumentTemplateDto>> UploadAsync(DocumentTemplateUpload upload, CancellationToken cancellationToken);

    /// <summary>The stored DOCX.</summary>
    Task<ServiceResult<GridFile>> GetFileAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>A SAS link to the stored DOCX.</summary>
    Task<ServiceResult<MyMassFuture.Shared.DTOs.Records.FileLinkDto>> GetFileLinkAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The template filled with Maya Santos's data, as a PDF (TEMPLATE_RENDER_FAILED).</summary>
    Task<ServiceResult<GridFile>> GetPreviewAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Publishes a Draft and retires the Published version of the same code and language in one transaction
    /// (TEMPLATE_NOT_DRAFT, TEMPLATE_UNKNOWN_PLACEHOLDER with the names in <c>data</c>).
    /// </summary>
    Task<ServiceResult<DocumentTemplateDto>> PublishAsync(Guid id, CancellationToken cancellationToken);
}
