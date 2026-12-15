using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Profiles;

namespace MyMassFuture.Api.Controllers;

/// <summary>The section library and question bank (DHE_CONSOLE_PLAN.md section 8.3): staff read, administrators change.</summary>
[Route("api/console")]
[Authorize(Policy = PolicyConstants.Staff)]
public sealed class ProfileLibraryController : ApiControllerBase
{
    private readonly IProfileLibraryService _library;

    public ProfileLibraryController(IProfileLibraryService library)
    {
        _library = library;
    }

    [HttpGet("profile-sections")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<GridResult<ProfileSectionAdminDto>>>> Sections(CancellationToken cancellationToken) =>
        FromResult(await _library.GetSectionsAsync(cancellationToken));

    [HttpPost("profile-sections")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ProfileSectionAdminDto>>> CreateSection(SaveProfileSectionRequest request, CancellationToken cancellationToken) =>
        FromResult(await _library.CreateSectionAsync(request, cancellationToken), HttpStatusCode.Created);

    [HttpPut("profile-sections/{id:guid}")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ProfileSectionAdminDto>>> UpdateSection(Guid id, SaveProfileSectionRequest request, CancellationToken cancellationToken) =>
        FromResult(await _library.UpdateSectionAsync(id, request, cancellationToken));

    [HttpGet("profile-questions")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<GridResult<ProfileQuestionAdminDto>>>> Questions(CancellationToken cancellationToken) =>
        FromResult(await _library.GetQuestionsAsync(cancellationToken));

    [HttpGet("profile-questions/{id:guid}")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<ProfileQuestionAdminDto>>> Question(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _library.GetQuestionAsync(id, cancellationToken));

    [HttpPost("profile-questions")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ProfileQuestionAdminDto>>> CreateQuestion(SaveProfileQuestionRequest request, CancellationToken cancellationToken) =>
        FromResult(await _library.CreateQuestionAsync(request, cancellationToken), HttpStatusCode.Created);

    [HttpPut("profile-questions/{id:guid}")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<ProfileQuestionAdminDto>>> UpdateQuestion(Guid id, SaveProfileQuestionRequest request, CancellationToken cancellationToken) =>
        FromResult(await _library.UpdateQuestionAsync(id, request, cancellationToken));
}
