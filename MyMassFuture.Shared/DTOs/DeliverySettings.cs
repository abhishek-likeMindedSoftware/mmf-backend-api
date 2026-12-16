namespace MyMassFuture.Shared.DTOs;

/// <summary>
/// The <c>Delivery</c> configuration section: how the API sends enrollment intent records to the colleges
/// (MASTER_PLAN.md section 9, 03-business-rules.md section 6). Channel rows hold a secret name only; the secret itself
/// comes from user secrets in development and the key vault in production (<see cref="Secrets"/>).
/// </summary>
public sealed class DeliverySettings
{
    public const string SectionName = "Delivery";

    public const int DefaultTimeoutSeconds = 15;

    /// <summary>How long one send waits for the college to answer.</summary>
    public int TimeoutSeconds { get; set; } = DefaultTimeoutSeconds;

    /// <summary>
    /// Development and Demo only: every REST delivery goes to <c>{FakeEndpointBaseUrl}/{institutionCode}</c> (the API's
    /// FakeInstitutionEndpoint) instead of the channel's address. Ignored in every other environment.
    /// </summary>
    public string? FakeEndpointBaseUrl { get; set; }

    /// <summary>The college whose fake endpoint fails the first two attempts of each delivery, to show retries (03-business-rules.md section 6).</summary>
    public string? FakeEndpointFailingInstitutionCode { get; set; }

    /// <summary>The channel secrets by secret name (sent as the <c>X-Api-Key</c> header). Never in appsettings: user secrets or the key vault.</summary>
    public Dictionary<string, string> Secrets { get; set; } = new(StringComparer.Ordinal);
}
