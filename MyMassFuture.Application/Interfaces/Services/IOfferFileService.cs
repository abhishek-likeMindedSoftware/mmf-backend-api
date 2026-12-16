using MyMassFuture.Application.Models.OfferFiles;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.OfferFiles;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Offer files in the console (03-business-rules.md section 5, DHE_CONSOLE_PLAN.md section 8.3 "Offer files"): upload,
/// validate, fix, reprocess and publish. DHE staff operators only.
/// </summary>
public interface IOfferFileService
{
    Task<ServiceResult<GridResult<OfferFileRowDto>>> GetFilesAsync(GridQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetFileValuesAsync(GridValuesQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<GridFile>> ExportFilesAsync(GridExportQuery query, CancellationToken cancellationToken);

    /// <summary>The blank upload template: a CSV with the layout's column headings and one example row.</summary>
    ServiceResult<GridFile> GetTemplate();

    /// <summary>Stores the original and its rows as a new version for the term, status Received. Validation is a separate step.</summary>
    Task<ServiceResult<OfferFileRowDto>> UploadAsync(OfferFileUpload upload, CancellationToken cancellationToken);

    Task<ServiceResult<OfferFileDetailDto>> GetFileAsync(Guid id, CancellationToken cancellationToken);

    Task<ServiceResult<GridResult<OfferFileRecordDto>>> GetRecordsAsync(Guid id, GridQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetRecordValuesAsync(Guid id, GridValuesQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<GridFile>> ExportRecordsAsync(Guid id, GridExportQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<GridResult<ConsoleOfferRowDto>>> GetOffersAsync(Guid id, GridQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetOfferValuesAsync(Guid id, GridValuesQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<GridFile>> ExportOffersAsync(Guid id, GridExportQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<AuditEntryDto>>> GetHistoryAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Checks every row again (first validation, or after the reference data changed).</summary>
    Task<ServiceResult<OfferFileDetailDto>> ValidateAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Checks only the rows in Error or Duplicate again.</summary>
    Task<ServiceResult<OfferFileDetailDto>> ReprocessAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Replaces a failed row's values and checks it again.</summary>
    Task<ServiceResult<OfferFileRecordDto>> FixRecordAsync(Guid recordId, FixRecordRequest request, CancellationToken cancellationToken);

    Task<ServiceResult<PublishPreviewDto>> GetPublishPreviewAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Loads the file into offers and makes it the term's current file, in one transaction.</summary>
    Task<ServiceResult<OfferFileDetailDto>> PublishAsync(Guid id, CancellationToken cancellationToken);
}
