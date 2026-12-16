using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using MyMassFuture.Infrastructure.Services;
using MyMassFuture.Shared.DTOs;

namespace MyMassFuture.Api.Controllers;

/// <summary>
/// FakeInstitutionEndpoint (03-business-rules.md section 6), Development and Demo only: stands in for every college's
/// admissions system. It accepts every record, except for the college named by
/// <see cref="DeliverySettings.FakeEndpointFailingInstitutionCode"/>, which refuses the first two attempts of each delivery
/// so retries can be shown. It keeps no state: the attempt number comes from the sender's header. Outside Development and
/// Demo the controller is left out of the app (<c>DemoControllerFeatureProvider</c>).
/// </summary>
[Route("api/dev/fake-institution")]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class FakeInstitutionController : ControllerBase
{
    /// <summary>How many attempts the failing college refuses before it accepts.</summary>
    public const int FailingAttempts = 2;

    private readonly DeliverySettings _settings;
    private readonly ILogger<FakeInstitutionController> _logger;

    public FakeInstitutionController(IOptions<DeliverySettings> settings, ILogger<FakeInstitutionController> logger)
    {
        _settings = settings.Value;
        _logger = logger;
    }

    [HttpPost("{institutionCode}")]
    [Consumes("application/json")]
    public IActionResult Receive(string institutionCode, [FromBody] System.Text.Json.JsonElement payload)
    {
        var attempt = int.TryParse(
            Request.Headers[HttpInstitutionDeliverySender.AttemptHeader].ToString(),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var parsed) ? parsed : 1;
        var idempotencyKey = Request.Headers[HttpInstitutionDeliverySender.IdempotencyKeyHeader].ToString();

        if (string.Equals(institutionCode, _settings.FakeEndpointFailingInstitutionCode, StringComparison.OrdinalIgnoreCase)
            && attempt <= FailingAttempts)
        {
            _logger.LogInformation("Fake college {InstitutionCode} refused attempt {Attempt} of {IdempotencyKey}", institutionCode, attempt, idempotencyKey);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, "The admissions system is busy. Try again later.");
        }

        _logger.LogInformation("Fake college {InstitutionCode} accepted attempt {Attempt} of {IdempotencyKey}", institutionCode, attempt, idempotencyKey);
        return Accepted(new { receivedBy = institutionCode, idempotencyKey, payloadKind = payload.ValueKind.ToString() });
    }
}
