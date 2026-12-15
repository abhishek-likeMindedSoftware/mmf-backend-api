namespace MyMassFuture.Shared.DTOs;

/// <summary>
/// The <c>Seed</c> configuration section (06-seed-data.md). The demo data loads only when <see cref="Enabled"/> is true,
/// at API startup and in the <c>MyMassFuture.Seed</c> console app. The seed never creates or applies migrations: the
/// database must already be at the latest migration.
/// </summary>
public sealed class SeedSettings
{
    public const string SectionName = "Seed";

    /// <summary>Off by default. Turn on in an environment's appsettings to load the demo data into an empty database.</summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// The folder with the seed CSV files. Absolute, or relative to the content root. When empty, the seed looks for
    /// <c>Documents/seed</c> in the content root and its parent folders.
    /// </summary>
    public string? DataDirectory { get; set; }

    /// <summary>The password of every persona account. From user secrets or the key vault only, never appsettings.</summary>
    public string? DemoPassword { get; set; }
}
