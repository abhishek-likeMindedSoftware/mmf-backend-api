using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.OfferFiles;
using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Api.Controllers;

/// <summary>The console Students grid and Student 360 (DHE_CONSOLE_PLAN.md sections 8.1, 8.3 and 8.4). DHE staff only.</summary>
[Route("api/console/students")]
[Authorize(Policy = PolicyConstants.Staff)]
public sealed class StudentsController : ApiControllerBase
{
    private readonly IStudentGridService _students;
    private readonly IStudentRecordService _records;
    private readonly IStudent360Service _tabs;

    public StudentsController(IStudentGridService students, IStudentRecordService records, IStudent360Service tabs)
    {
        _students = students;
        _records = records;
        _tabs = tabs;
    }

    [HttpGet]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<GridResult<StudentRowDto>>>> List([FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _students.GetPageAsync(query, cancellationToken));

    /// <summary>The distinct values of one column, for its filter checklist.</summary>
    [HttpGet("values")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> Values([FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _students.GetValuesAsync(query, cancellationToken));

    /// <summary>Every matching student as CSV or XLSX (at most 50,000 rows; audited).</summary>
    [HttpGet("export")]
    [Authorize(Policy = PolicyConstants.Staff)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> Export([FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _students.ExportAsync(query, cancellationToken));

    [HttpGet("{id:guid}")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<Student360Dto>>> Get(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _records.GetAsync(id, cancellationToken));

    [HttpGet("{id:guid}/linking")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<StudentLinkingTabDto>>> Linking(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _records.GetLinkingAsync(id, cancellationToken));

    [HttpGet("{id:guid}/profile")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<StudentProfileTabDto>>> Profile(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _tabs.GetProfileAsync(id, cancellationToken));

    /// <summary>The student's offers as a grid (the Offers grid's fields).</summary>
    [HttpGet("{id:guid}/offers")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<GridResult<ConsoleOfferRowDto>>>> Offers(Guid id, [FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _tabs.GetOffersAsync(id, query, cancellationToken));

    [HttpGet("{id:guid}/offers/values")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> OfferValues(
        Guid id, [FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _tabs.GetOfferValuesAsync(id, query, cancellationToken));

    [HttpGet("{id:guid}/offers/export")]
    [Authorize(Policy = PolicyConstants.Staff)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> ExportOffers(Guid id, [FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _tabs.ExportOffersAsync(id, query, cancellationToken));

    [HttpGet("{id:guid}/claims")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ConsoleClaimRowDto>>>> Claims(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _tabs.GetClaimsAsync(id, cancellationToken));

    [HttpGet("{id:guid}/guardians")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ConsoleGuardianAccessDto>>>> Guardians(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _tabs.GetGuardiansAsync(id, cancellationToken));

    /// <summary>The student's audit entries, newest first, 50 a page.</summary>
    [HttpGet("{id:guid}/history")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<Paged<AuditEntryDto>>>> History(Guid id, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
        FromResult(await _tabs.GetHistoryAsync(id, page, cancellationToken));

    [HttpPut("{id:guid}/contact")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<StudentProfileTabDto>>> UpdateContact(
        Guid id, [FromBody] UpdateStudentContactRequest request, CancellationToken cancellationToken) =>
        FromResult(await _tabs.UpdateContactAsync(id, request, cancellationToken));

    [HttpPost("{id:guid}/unlock")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<Student360Dto>>> Unlock(Guid id, [FromBody] ReasonRequest request, CancellationToken cancellationToken) =>
        FromResult(await _records.UnlockAsync(id, request, cancellationToken));

    [HttpPost("{id:guid}/link")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<Student360Dto>>> Link(Guid id, [FromBody] LinkStudentRequest request, CancellationToken cancellationToken) =>
        FromResult(await _records.LinkAsync(id, request, cancellationToken));

    [HttpPost("{id:guid}/unlink")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<Student360Dto>>> Unlink(Guid id, [FromBody] ReasonRequest request, CancellationToken cancellationToken) =>
        FromResult(await _records.UnlinkAsync(id, request, cancellationToken));
}
