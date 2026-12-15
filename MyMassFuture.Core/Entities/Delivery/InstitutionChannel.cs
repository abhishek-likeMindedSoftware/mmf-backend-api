using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>How an institution receives claims. One active channel per institution.</summary>
public class InstitutionChannel : BaseEntity
{
    public Guid InstitutionId { get; set; }
    public Institution Institution { get; set; } = null!;

    public ChannelType ChannelType { get; set; }
    public string? EndpointUrl { get; set; }

    /// <summary>A key vault secret name, never the secret itself.</summary>
    public string? SecretName { get; set; }

    public string PayloadVersion { get; set; } = "1.0";
    public bool IsActive { get; set; } = true;
}
