using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Api.Controllers;

/// <summary>The console Students grid (DHE_CONSOLE_PLAN.md sections 8.1 and 8.4). DHE staff only.</summary>
[Route("api/console/students")]
[Authorize(Policy = PolicyConstants.Staff)]
public sealed class StudentsController : ApiControllerBase
{
    private readonly IStudentGridService _students;

    public StudentsController(IStudentGridService students)
    {
        _students = students;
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
}
