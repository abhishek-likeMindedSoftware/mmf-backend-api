using System.Net;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;

namespace MyMassFuture.Api.Controllers;

/// <summary>
/// Base for every controller. Controllers stay thin: bind the request, call one service method, return
/// <c>FromResult(result)</c>. No try/catch in actions; <c>ExceptionHandlingMiddleware</c> handles the unexpected.
/// Each controller still declares <c>[Authorize(Policy = ...)]</c> or <c>[AllowAnonymous]</c>.
/// </summary>
[ApiController]
[Produces("application/json")]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status500InternalServerError)]
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>Maps a service result to the envelope and status code (400, 403, 404, 409).</summary>
    protected ActionResult<ApiResponse<T>> FromResult<T>(ServiceResult<T> result, HttpStatusCode successStatus = HttpStatusCode.OK)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.Success)
        {
            return new ObjectResult(new ApiResponse<T>(successStatus, result.Message, result.Data)) { StatusCode = (int)successStatus };
        }

        return Failure(result);
    }

    /// <summary>For service methods that return no data.</summary>
    protected ActionResult<ApiResponse<object>> FromResult(ServiceResult result, HttpStatusCode successStatus = HttpStatusCode.OK)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.Success)
        {
            return new ObjectResult(new ApiResponse<object>(successStatus, result.Message)) { StatusCode = (int)successStatus };
        }

        return Failure(result);
    }

    /// <summary>A grid export as a file download, or the failure envelope (400 VALIDATION_FAILED, EXPORT_TOO_LARGE).</summary>
    protected ActionResult FromFile(ServiceResult<GridFile> result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Success && result.Data is { } file ? File(file.Content, file.ContentType, file.FileName) : Failure(result);
    }

    internal static ObjectResult Failure(ServiceResult result)
    {
        if (result.Errors is not null)
        {
            return ApiResponses.ValidationFailed(result.Errors, result.Message);
        }

        var status = StatusFor(result.Kind);
        return new ObjectResult(new ApiResponse<object>(status, result.Message, result.ErrorData, result.ErrorCode)) { StatusCode = (int)status };
    }

    internal static HttpStatusCode StatusFor(ServiceResultKind kind) => kind switch
    {
        ServiceResultKind.Ok => HttpStatusCode.OK,
        ServiceResultKind.Invalid => HttpStatusCode.BadRequest,
        ServiceResultKind.Unauthorized => HttpStatusCode.Unauthorized,
        ServiceResultKind.NotFound => HttpStatusCode.NotFound,
        ServiceResultKind.Forbidden => HttpStatusCode.Forbidden,
        ServiceResultKind.Conflict => HttpStatusCode.Conflict,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown result kind."),
    };
}
