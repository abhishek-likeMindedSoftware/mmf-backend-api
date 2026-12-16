namespace MyMassFuture.Shared.DTOs;

/// <summary>
/// The <c>AzureBlobSettings</c> configuration section. With a connection string, every stored file (student uploads, offer
/// files, document templates) goes to one private container; without one, to the local <c>FileStorage</c> folder.
/// </summary>
public sealed class AzureBlobSettings
{
    public const string SectionName = "AzureBlobSettings";
    public const int DefaultSasMinutes = 5;

    /// <summary>How long a SAS link to view or download a file works.</summary>
    public int SasMinutes { get; set; } = DefaultSasMinutes;

    /// <summary>The storage account connection string: a secret, so user secrets or the key vault only.</summary>
    public string? BlobConString { get; set; }

    /// <summary>The name of the container, which must already exist.</summary>
    public string? ContainerId { get; set; }
}
