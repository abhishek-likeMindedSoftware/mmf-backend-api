using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.DataSources;

namespace MyMassFuture.Api.Controllers;

/// <summary>
/// The console Data Sources and Field Mappings pages (DHE_CONSOLE_PLAN.md section 8.3): staff operators read and run the
/// sources; only Program Administrators change field mappings, with a reason.
/// </summary>
[Route("api/console/data-sources")]
[Authorize(Policy = PolicyConstants.StaffOperator)]
public sealed class DataSourcesController : ApiControllerBase
{
    private readonly IDataSourceService _sources;

    public DataSourcesController(IDataSourceService sources)
    {
        _sources = sources;
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<DataSourceRowDto>>>> List(CancellationToken cancellationToken) =>
        FromResult(await _sources.ListAsync(cancellationToken));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ApiResponse<DataSourceDetailDto>>> Get(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _sources.GetAsync(id, cancellationToken));

    /// <summary>Runs the source now and returns the finished run (not for upload-only sources).</summary>
    [HttpPost("{id:guid}/run")]
    public async Task<ActionResult<ApiResponse<DataSourceRunDto>>> Run(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _sources.RunAsync(id, cancellationToken));

    /// <summary>Replaces the source's field mappings with the list sent, in its order (Program Administrators, with a reason).</summary>
    [HttpPut("{id:guid}/mappings")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<DataSourceDetailDto>>> UpdateMappings(
        Guid id, [FromBody] UpdateMappingsRequest request, CancellationToken cancellationToken) =>
        FromResult(await _sources.UpdateMappingsAsync(id, request, cancellationToken));
}
