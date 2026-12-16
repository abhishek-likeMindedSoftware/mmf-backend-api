using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>Adds and updates DESE student records from an .xlsx or .csv file, matched by SASID (staff who can change records).</summary>
public interface IStudentImportService
{
    Task<ServiceResult<SpreadsheetImportResultDto>> ImportAsync(string fileName, long length, Stream content, CancellationToken cancellationToken);

    /// <summary>An empty workbook with the column headings the import reads.</summary>
    ServiceResult<GridFile> GetTemplate();
}
