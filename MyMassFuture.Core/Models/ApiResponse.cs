using System.Net;
using System.Text.Json.Serialization;

namespace MyMassFuture.Core.Models;

/// <summary>
/// The envelope on every response: <c>{ timestamp, status, statusText, message, data, errorCode? }</c>.
/// Copied from axcces-manager <c>Axcces.Core.Models.ApiResponse&lt;T&gt;</c>.
/// </summary>
public class ApiResponse<T>
{
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public int Status { get; set; }
    public string StatusText => ((HttpStatusCode)Status).ToString();
    public string Message { get; set; } = string.Empty;
    public T? Data { get; set; }

    /// <summary>Machine-readable reason the front ends act on, for example VALIDATION_FAILED. Omitted when null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ErrorCode { get; set; }

    public ApiResponse()
    {
    }

    public ApiResponse(HttpStatusCode statusCode, string message, T? data = default, string? errorCode = null)
    {
        Status = (int)statusCode;
        Message = message;
        Data = data;
        ErrorCode = errorCode;
    }
}
