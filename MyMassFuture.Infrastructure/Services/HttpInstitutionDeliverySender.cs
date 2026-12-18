using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Deliveries;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Services;

/// <summary>
/// Sends an enrollment intent record to a college (03-business-rules.md section 6): an HTTPS POST of the payload JSON for
/// RestApi channels, with an idempotency key so a college can ignore a repeat. Sftp and Crm channels are not built yet,
/// so their attempts fail with a clear message. Portal channels never get here: the dispatcher completes them without a
/// transfer. In Development and Demo every REST delivery goes to the API's
/// FakeInstitutionEndpoint when <see cref="DeliverySettings.FakeEndpointBaseUrl"/> is set. The channel secret is sent as a
/// header and never logged.
/// </summary>
public sealed class HttpInstitutionDeliverySender : IInstitutionDeliverySender
{
    /// <summary>The named HttpClient (registered in <c>AddInfrastructure</c>).</summary>
    public const string HttpClientName = "InstitutionDelivery";

    public const string IdempotencyKeyHeader = "Idempotency-Key";
    public const string AttemptHeader = "X-MMF-Attempt";
    public const string PayloadVersionHeader = "X-MMF-Payload-Version";
    public const string ApiKeyHeader = "X-Api-Key";

    private const int ErrorBodyMaxLength = 300;

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly DeliverySettings _settings;
    private readonly bool _fakeEndpointAllowed;
    private readonly ILogger<HttpInstitutionDeliverySender> _logger;

    public HttpInstitutionDeliverySender(
        IHttpClientFactory httpClientFactory,
        IOptions<DeliverySettings> settings,
        IHostEnvironment environment,
        ILogger<HttpInstitutionDeliverySender> logger)
    {
        _httpClientFactory = httpClientFactory;
        _settings = settings.Value;
        _fakeEndpointAllowed = AppEnvironment.IsDemoAllowed(environment);
        _logger = logger;
    }

    public async Task<DeliverySendResult> SendAsync(DeliverySendRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.ChannelType != ChannelType.RestApi)
        {
            return new DeliverySendResult(false, null, $"{request.ChannelType} delivery is not available yet. Send the record by another route and acknowledge it.", 0);
        }

        var endpoint = ResolveEndpoint(request);
        if (endpoint is null)
        {
            return new DeliverySendResult(false, null, "The college channel has no valid web address.", 0);
        }

        using var message = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(request.PayloadJson, Encoding.UTF8, "application/json"),
        };
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        message.Headers.TryAddWithoutValidation(IdempotencyKeyHeader, request.DeliveryId.ToString("D"));
        message.Headers.TryAddWithoutValidation(AttemptHeader, request.AttemptNumber.ToString(CultureInfo.InvariantCulture));
        message.Headers.TryAddWithoutValidation(PayloadVersionHeader, request.PayloadVersion);
        if (!string.IsNullOrWhiteSpace(request.SecretName)
            && _settings.Secrets.TryGetValue(request.SecretName, out var secret)
            && !string.IsNullOrEmpty(secret))
        {
            message.Headers.TryAddWithoutValidation(ApiKeyHeader, secret);
        }

        var client = _httpClientFactory.CreateClient(HttpClientName);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _settings.TimeoutSeconds)));

        var stopwatch = Stopwatch.StartNew();
        try
        {
            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var duration = Elapsed(stopwatch);
            var status = (int)response.StatusCode;
            if (response.IsSuccessStatusCode)
            {
                _logger.LogInformation(
                    "Delivery {DeliveryId} attempt {Attempt} to {InstitutionCode} accepted with HTTP {Status} in {DurationMs} ms",
                    request.DeliveryId, request.AttemptNumber, request.InstitutionCode, status, duration);
                return new DeliverySendResult(true, status, null, duration);
            }

            var body = await ReadErrorBodyAsync(response, timeout.Token);
            _logger.LogWarning(
                "Delivery {DeliveryId} attempt {Attempt} to {InstitutionCode} refused with HTTP {Status} in {DurationMs} ms",
                request.DeliveryId, request.AttemptNumber, request.InstitutionCode, status, duration);
            var error = string.IsNullOrWhiteSpace(body)
                ? $"The college answered HTTP {status} ({response.ReasonPhrase})."
                : $"The college answered HTTP {status}: {body}";
            return new DeliverySendResult(false, status, error, duration);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            var duration = Elapsed(stopwatch);
            _logger.LogWarning(
                "Delivery {DeliveryId} attempt {Attempt} to {InstitutionCode} timed out after {DurationMs} ms",
                request.DeliveryId, request.AttemptNumber, request.InstitutionCode, duration);
            return new DeliverySendResult(false, null, $"The college did not answer within {_settings.TimeoutSeconds} seconds.", duration);
        }
        catch (HttpRequestException ex)
        {
            var duration = Elapsed(stopwatch);
            _logger.LogWarning(ex,
                "Delivery {DeliveryId} attempt {Attempt} to {InstitutionCode} could not reach the college",
                request.DeliveryId, request.AttemptNumber, request.InstitutionCode);
            return new DeliverySendResult(false, null, "The college could not be reached.", duration);
        }
    }

    private Uri? ResolveEndpoint(DeliverySendRequest request)
    {
        var address = _fakeEndpointAllowed && !string.IsNullOrWhiteSpace(_settings.FakeEndpointBaseUrl)
            ? $"{_settings.FakeEndpointBaseUrl.TrimEnd('/')}/{Uri.EscapeDataString(request.InstitutionCode)}"
            : request.EndpointUrl;

        return Uri.TryCreate(address, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? uri
            : null;
    }

    private static async Task<string?> ReadErrorBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = (await response.Content.ReadAsStringAsync(cancellationToken)).Trim();
        if (body.Length == 0)
        {
            return null;
        }

        return body.Length <= ErrorBodyMaxLength ? body : body[..ErrorBodyMaxLength];
    }

    private static int Elapsed(Stopwatch stopwatch) =>
        (int)Math.Min(int.MaxValue, stopwatch.ElapsedMilliseconds);
}
