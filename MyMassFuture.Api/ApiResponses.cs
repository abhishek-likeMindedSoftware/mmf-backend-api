using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;

namespace MyMassFuture.Api;

/// <summary>
/// Writes the <see cref="ApiResponse{T}"/> envelope from places outside a controller: model validation,
/// the JWT challenge, the rate limiter, the exception middleware and empty status codes such as unknown routes.
/// </summary>
public static class ApiResponses
{
    /// <summary>The 400 for invalid request bodies: errorCode VALIDATION_FAILED, <c>data.errors</c> per field.</summary>
    public static IActionResult FromModelState(ActionContext context)
    {
        var errors = context.ModelState
            .Where(kv => kv.Value is { Errors.Count: > 0 })
            .ToDictionary(
                kv => ToFieldName(kv.Key),
                kv => kv.Value!.Errors.Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? "This value is not valid." : e.ErrorMessage).ToArray());

        return ValidationFailed(errors, ServiceResult.DefaultValidationMessage);
    }

    public static ObjectResult ValidationFailed(IReadOnlyDictionary<string, string[]> errors, string message) =>
        new(new ApiResponse<ValidationErrorsDto>(HttpStatusCode.BadRequest, message, new ValidationErrorsDto(errors), ErrorCodes.ValidationFailed))
        {
            StatusCode = StatusCodes.Status400BadRequest,
        };

    /// <summary>Writes an envelope with no data directly to the response.</summary>
    public static Task WriteAsync(HttpResponse response, HttpStatusCode status, string message, string? errorCode = null)
    {
        if (response.HasStarted)
        {
            return Task.CompletedTask;
        }

        var jsonOptions = response.HttpContext.RequestServices.GetService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>()?.Value.SerializerOptions
            ?? new JsonSerializerOptions(JsonSerializerDefaults.Web);

        response.StatusCode = (int)status;
        response.ContentType = "application/json; charset=utf-8";
        return response.WriteAsync(JsonSerializer.Serialize(new ApiResponse<object?>(status, message, null, errorCode), jsonOptions));
    }

    /// <summary>Gives empty error responses (unknown route, 405) the envelope too.</summary>
    public static Task WriteStatusCodePageAsync(StatusCodeContext context)
    {
        var response = context.HttpContext.Response;
        return response.StatusCode switch
        {
            StatusCodes.Status404NotFound => WriteAsync(response, HttpStatusCode.NotFound, ServiceResult.DefaultNotFoundMessage, ErrorCodes.NotFound),
            StatusCodes.Status405MethodNotAllowed => WriteAsync(response, HttpStatusCode.MethodNotAllowed, "This action is not allowed here."),
            _ => WriteAsync(response, (HttpStatusCode)response.StatusCode, ((HttpStatusCode)response.StatusCode).ToString()),
        };
    }

    /// <summary>"Email" and "$.email" both become "email", matching the camelCase JSON field names.</summary>
    private static string ToFieldName(string key)
    {
        var name = key.StartsWith("$.", StringComparison.Ordinal) ? key[2..] : key;
        return string.IsNullOrEmpty(name) ? "body" : char.ToLowerInvariant(name[0]) + name[1..];
    }
}
