namespace MyMassFuture.Shared.DTOs;

/// <summary>
/// The <c>FileStorage</c> configuration section: where uploaded originals (offer files, later documents) are kept.
/// Development and Demo use a local folder; production uses Azure Blob Storage (MASTER_PLAN.md section 10).
/// </summary>
public sealed class FileStorageSettings
{
    public const string SectionName = "FileStorage";

    /// <summary>The local folder, absolute or relative to the content root. Defaults to <c>App_Data/files</c>.</summary>
    public string? RootPath { get; set; }
}
