using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Reference;

namespace MyMassFuture.Api.Controllers;

/// <summary>
/// The endpoints every Reference Data set has (DHE_CONSOLE_PLAN.md section 8.3): the grid with values and export, one
/// item, add and change. DHE staff read; Program Administrators write. There is no delete: deactivate instead.
/// </summary>
[Authorize(Policy = PolicyConstants.Staff)]
public abstract class ReferenceSetControllerBase<TDto> : ApiControllerBase
    where TDto : class
{
    private readonly IReferenceDataService _reference;

    protected ReferenceSetControllerBase(IReferenceDataService reference)
    {
        _reference = reference;
    }

    [HttpGet]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<GridResult<TDto>>>> List([FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _reference.GetPageAsync<TDto>(query, cancellationToken));

    [HttpGet("values")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> Values([FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _reference.GetValuesAsync<TDto>(query, cancellationToken));

    [HttpGet("export")]
    [Authorize(Policy = PolicyConstants.Staff)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> Export([FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _reference.ExportAsync<TDto>(query, cancellationToken));

    [HttpGet("{id:guid}")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<TDto>>> Get(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _reference.GetAsync<TDto>(id, cancellationToken));

    [HttpPost]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<TDto>>> Create([FromBody] SaveReferenceRequest<TDto> request, CancellationToken cancellationToken) =>
        FromResult(await _reference.CreateAsync(request, cancellationToken), HttpStatusCode.Created);

    [HttpPut("{id:guid}")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<TDto>>> Update(Guid id, [FromBody] SaveReferenceRequest<TDto> request, CancellationToken cancellationToken) =>
        FromResult(await _reference.UpdateAsync(id, request, cancellationToken));
}

[Route("api/console/reference/institutions")]
public sealed class ReferenceInstitutionsController(IReferenceDataService reference, IInstitutionImportService import)
    : ReferenceSetControllerBase<InstitutionDto>(reference)
{
    /// <summary>Adds and updates colleges by code from an .xlsx or .csv file.</summary>
    [HttpPost("import")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<ActionResult<ApiResponse<SpreadsheetImportResultDto>>> Import(IFormFile? file, CancellationToken cancellationToken) =>
        await FromUpload(file, (name, length, content) => import.ImportAsync(name, length, content, cancellationToken));

    /// <summary>An empty .xlsx with the column headings the import reads.</summary>
    [HttpGet("import-template")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public ActionResult ImportTemplate() => FromFile(import.GetTemplate());
}

[Route("api/console/reference/programs")]
public sealed class ReferenceProgramsController(IReferenceDataService reference) : ReferenceSetControllerBase<ProgramRefDto>(reference);

[Route("api/console/reference/terms")]
public sealed class ReferenceTermsController(IReferenceDataService reference) : ReferenceSetControllerBase<TermDetailDto>(reference);

[Route("api/console/reference/high-schools")]
public sealed class ReferenceHighSchoolsController(IReferenceDataService reference) : ReferenceSetControllerBase<HighSchoolDto>(reference);

[Route("api/console/reference/interest-areas")]
public sealed class ReferenceInterestAreasController(IReferenceDataService reference) : ReferenceSetControllerBase<InterestAreaDto>(reference);

[Route("api/console/reference/lookup-categories")]
public sealed class ReferenceLookupCategoriesController(IReferenceDataService reference) : ReferenceSetControllerBase<LookupCategoryDto>(reference);

[Route("api/console/reference/lookups")]
public sealed class ReferenceLookupsController(IReferenceDataService reference) : ReferenceSetControllerBase<LookupValueDto>(reference);

[Route("api/console/reference/channels")]
public sealed class ReferenceChannelsController(IReferenceDataService reference) : ReferenceSetControllerBase<ChannelDto>(reference);


// The Rules sets (DHE_CONSOLE_PLAN.md section 11, /rules/*): Program Administrators read them too. The class policy adds to
// the base's, so every action needs ProgramAdministrator.

[Route("api/console/reference/field-policies")]
[Authorize(Policy = PolicyConstants.ProgramAdministrator)]
public sealed class ReferenceFieldPoliciesController(IReferenceDataService reference) : ReferenceSetControllerBase<FieldPolicyDto>(reference);

[Route("api/console/reference/identity-questions")]
[Authorize(Policy = PolicyConstants.ProgramAdministrator)]
public sealed class ReferenceIdentityQuestionsController(IReferenceDataService reference) : ReferenceSetControllerBase<IdentityQuestionRuleDto>(reference);

[Route("api/console/reference/task-templates")]
[Authorize(Policy = PolicyConstants.ProgramAdministrator)]
public sealed class ReferenceTaskTemplatesController(IReferenceDataService reference) : ReferenceSetControllerBase<TaskTemplateDto>(reference);
