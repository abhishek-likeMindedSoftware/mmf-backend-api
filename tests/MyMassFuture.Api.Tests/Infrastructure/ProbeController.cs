using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Api.Controllers;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Infrastructure;

/// <summary>A test-only controller for pipeline tests. Loaded only by <see cref="ProbeApiFactory"/>.</summary>
/// <remarks>Policies are on the actions: a controller-level policy and an action-level policy must BOTH pass.</remarks>
[Route("api/test-probe")]
public sealed class ProbeController : ApiControllerBase
{
    public const string SecretDetail = "connection string Password=hunter2";

    [HttpGet("staff")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public ActionResult<ApiResponse<string>> Staff() => FromResult(ServiceResult<string>.Ok("hello"));

    [HttpGet("institution")]
    [Authorize(Policy = PolicyConstants.InstitutionUser)]
    public ActionResult<ApiResponse<string>> Institution() => FromResult(ServiceResult<string>.Ok("college"));

    [HttpGet("linked-student")]
    [Authorize(Policy = PolicyConstants.LinkedStudent)]
    public ActionResult<ApiResponse<string>> LinkedStudent() => FromResult(ServiceResult<string>.Ok("linked"));

    [HttpGet("throw")]
    [AllowAnonymous]
    public ActionResult<ApiResponse<string>> Throw() => throw new InvalidOperationException(SecretDetail);

    [HttpPost("validate")]
    [AllowAnonymous]
    public ActionResult<ApiResponse<string>> Validate(ProbeRequest request) => FromResult(ServiceResult<string>.Ok(request.Email));

    [HttpGet("result/{kind}")]
    [AllowAnonymous]
    public ActionResult<ApiResponse<object>> Result(ServiceResultKind kind) => FromResult(kind switch
    {
        ServiceResultKind.Ok => ServiceResult.Ok(),
        ServiceResultKind.Invalid => ServiceResult.Invalid("CLAIM_WINDOW_CLOSED", "The claim window is closed."),
        ServiceResultKind.Unauthorized => ServiceResult.Unauthorized(AuthErrorCodes.SessionEnded, "Your session has ended."),
        ServiceResultKind.NotFound => ServiceResult.NotFound(),
        ServiceResultKind.Forbidden => ServiceResult.Forbidden(),
        ServiceResultKind.Conflict => ServiceResult.Conflict("CLAIM_ACTIVE_EXISTS", "You already have a claimed spot."),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    });

    [HttpGet("created")]
    [AllowAnonymous]
    public ActionResult<ApiResponse<string>> CreatedProbe() => FromResult(ServiceResult<string>.Ok("new"), System.Net.HttpStatusCode.Created);

    [HttpGet("validation-result")]
    [AllowAnonymous]
    public ActionResult<ApiResponse<string>> ValidationResult() =>
        FromResult(ServiceResult<string>.ValidationFailed(new Dictionary<string, string[]> { ["mobilePhone"] = ["Enter a 10-digit number."] }));
}

public sealed class ProbeRequest
{
    [Required(ErrorMessage = "Enter an email address.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    public string Email { get; set; } = string.Empty;
}
