using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Core.Models;

/// <summary>What happened in a service call. <c>ApiControllerBase.FromResult</c> maps each kind to a status code.</summary>
public enum ServiceResultKind
{
    /// <summary>200 (or the status the action asks for, such as 201).</summary>
    Ok,

    /// <summary>400: a rule or validation failure.</summary>
    Invalid,

    /// <summary>401: the caller's session is missing or has ended (refresh).</summary>
    Unauthorized,

    /// <summary>404: not found, or outside the caller's scope.</summary>
    NotFound,

    /// <summary>403.</summary>
    Forbidden,

    /// <summary>409.</summary>
    Conflict,
}

/// <summary>
/// The result of every Application service method. axcces-manager <c>ResponseResult</c> plus
/// <see cref="ErrorCode"/>, <see cref="Kind"/> and per-field validation errors.
/// </summary>
public class ServiceResult
{
    public const string DefaultValidationMessage = "Check the highlighted fields.";
    public const string DefaultNotFoundMessage = "We could not find that page.";
    public const string DefaultForbiddenMessage = "You do not have access to this page.";

    public ServiceResultKind Kind { get; protected init; }
    public bool Success => Kind == ServiceResultKind.Ok;
    public string Message { get; protected init; } = string.Empty;
    public string? ErrorCode { get; protected init; }

    /// <summary>Per-field messages for VALIDATION_FAILED; sent as <c>data.errors</c>.</summary>
    public IReadOnlyDictionary<string, string[]>? Errors { get; protected init; }

    /// <summary>Extra data sent with a rule failure, such as the problem list of PROFILE_TEMPLATE_INVALID.</summary>
    public object? ErrorData { get; protected init; }

    protected ServiceResult()
    {
    }

    public static ServiceResult Ok(string message = "OK") =>
        new() { Kind = ServiceResultKind.Ok, Message = message };

    public static ServiceResult Invalid(string errorCode, string message) =>
        new() { Kind = ServiceResultKind.Invalid, ErrorCode = errorCode, Message = message };

    public static ServiceResult ValidationFailed(IReadOnlyDictionary<string, string[]> errors, string message = DefaultValidationMessage) =>
        new() { Kind = ServiceResultKind.Invalid, ErrorCode = ErrorCodes.ValidationFailed, Message = message, Errors = errors };

    public static ServiceResult Unauthorized(string errorCode, string message) =>
        new() { Kind = ServiceResultKind.Unauthorized, ErrorCode = errorCode, Message = message };

    public static ServiceResult NotFound(string message = DefaultNotFoundMessage, string errorCode = ErrorCodes.NotFound) =>
        new() { Kind = ServiceResultKind.NotFound, ErrorCode = errorCode, Message = message };

    public static ServiceResult Forbidden(string message = DefaultForbiddenMessage, string errorCode = ErrorCodes.Forbidden) =>
        new() { Kind = ServiceResultKind.Forbidden, ErrorCode = errorCode, Message = message };

    public static ServiceResult Conflict(string errorCode, string message) =>
        new() { Kind = ServiceResultKind.Conflict, ErrorCode = errorCode, Message = message };
}

/// <inheritdoc cref="ServiceResult"/>
public class ServiceResult<T> : ServiceResult
{
    public T? Data { get; private init; }

    private ServiceResult()
    {
    }

    public static ServiceResult<T> Ok(T data, string message = "OK") =>
        new() { Kind = ServiceResultKind.Ok, Message = message, Data = data };

    public static new ServiceResult<T> Invalid(string errorCode, string message) =>
        new() { Kind = ServiceResultKind.Invalid, ErrorCode = errorCode, Message = message };

    /// <summary>A 400 rule failure that sends <paramref name="errorData"/> as <c>data</c>.</summary>
    public static ServiceResult<T> Invalid(string errorCode, string message, object errorData) =>
        new() { Kind = ServiceResultKind.Invalid, ErrorCode = errorCode, Message = message, ErrorData = errorData };

    public static new ServiceResult<T> ValidationFailed(IReadOnlyDictionary<string, string[]> errors, string message = DefaultValidationMessage) =>
        new() { Kind = ServiceResultKind.Invalid, ErrorCode = ErrorCodes.ValidationFailed, Message = message, Errors = errors };

    public static new ServiceResult<T> Unauthorized(string errorCode, string message) =>
        new() { Kind = ServiceResultKind.Unauthorized, ErrorCode = errorCode, Message = message };

    public static new ServiceResult<T> NotFound(string message = DefaultNotFoundMessage, string errorCode = ErrorCodes.NotFound) =>
        new() { Kind = ServiceResultKind.NotFound, ErrorCode = errorCode, Message = message };

    public static new ServiceResult<T> Forbidden(string message = DefaultForbiddenMessage, string errorCode = ErrorCodes.Forbidden) =>
        new() { Kind = ServiceResultKind.Forbidden, ErrorCode = errorCode, Message = message };

    public static new ServiceResult<T> Conflict(string errorCode, string message) =>
        new() { Kind = ServiceResultKind.Conflict, ErrorCode = errorCode, Message = message };

    /// <summary>The same failure as <paramref name="failure"/>, typed for this result (a failed check passed up).</summary>
    public static ServiceResult<T> FailedFrom(ServiceResult failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        if (failure.Success)
        {
            throw new ArgumentException("Only a failed result can be passed up.", nameof(failure));
        }

        return new()
        {
            Kind = failure.Kind,
            ErrorCode = failure.ErrorCode,
            Message = failure.Message,
            Errors = failure.Errors,
            ErrorData = failure.ErrorData,
        };
    }
}
