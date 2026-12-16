using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Content;
using MyMassFuture.Shared.DTOs.Grid;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Content blocks, acknowledgments, consents and email templates in the console (DHE_CONSOLE_PLAN.md section 8.3,
/// 03-business-rules.md "Roles"). DHE staff read and preview; Program Administrators change drafts, make new versions,
/// translate and publish. <c>type</c> is a <see cref="ContentTypes"/> value; an unknown type is 404.
/// </summary>
public interface IContentService
{
    Task<ServiceResult<GridResult<ContentRowDto>>> GetPageAsync(string type, GridQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync(string type, GridValuesQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<GridFile>> ExportAsync(string type, GridExportQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<ContentDetailDto>> GetAsync(string type, Guid id, CancellationToken cancellationToken);

    /// <summary>Changes a draft (CONTENT_NOT_DRAFT, CONTENT_MERGE_FIELD_UNKNOWN, VALIDATION_FAILED).</summary>
    Task<ServiceResult<ContentDetailDto>> UpdateAsync(string type, Guid id, UpdateContentRequest request, CancellationToken cancellationToken);

    /// <summary>Copies the version to a new draft of the same key and language (CONTENT_DRAFT_EXISTS).</summary>
    Task<ServiceResult<ContentDetailDto>> NewVersionAsync(string type, Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Publishes a draft and retires the Published version of the same key and language in one transaction
    /// (CONTENT_NOT_DRAFT, CONTENT_MERGE_FIELD_UNKNOWN).
    /// </summary>
    Task<ServiceResult<ContentDetailDto>> PublishAsync(string type, Guid id, CancellationToken cancellationToken);

    /// <summary>Copies the version to a draft in another language (CONTENT_TRANSLATION_EXISTS; content blocks and email templates only).</summary>
    Task<ServiceResult<ContentDetailDto>> TranslateAsync(string type, Guid id, TranslateContentRequest request, CancellationToken cancellationToken);

    /// <summary>Renders unsaved text with Maya's data (CONTENT_MERGE_FIELD_UNKNOWN). Saves nothing.</summary>
    Task<ServiceResult<ContentPreviewDto>> PreviewAsync(ContentPreviewRequest request, CancellationToken cancellationToken);
}
