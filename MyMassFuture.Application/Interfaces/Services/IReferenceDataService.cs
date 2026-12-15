using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Reference;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// The console Reference Data sets (DHE_CONSOLE_PLAN.md section 8.3 "Settings and reference data"): institutions,
/// programs, terms, high schools, interest areas, lookup values and delivery channels, chosen by their DTO type.
/// DHE staff read; Program Administrators add and change, with a reason. There is no delete: rows are deactivated.
/// </summary>
public interface IReferenceDataService
{
    Task<ServiceResult<GridResult<TDto>>> GetPageAsync<TDto>(GridQuery query, CancellationToken cancellationToken)
        where TDto : class;

    Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync<TDto>(GridValuesQuery query, CancellationToken cancellationToken)
        where TDto : class;

    Task<ServiceResult<GridFile>> ExportAsync<TDto>(GridExportQuery query, CancellationToken cancellationToken)
        where TDto : class;

    Task<ServiceResult<TDto>> GetAsync<TDto>(Guid id, CancellationToken cancellationToken)
        where TDto : class;

    Task<ServiceResult<TDto>> CreateAsync<TDto>(SaveReferenceRequest<TDto> request, CancellationToken cancellationToken)
        where TDto : class;

    Task<ServiceResult<TDto>> UpdateAsync<TDto>(Guid id, SaveReferenceRequest<TDto> request, CancellationToken cancellationToken)
        where TDto : class;
}
