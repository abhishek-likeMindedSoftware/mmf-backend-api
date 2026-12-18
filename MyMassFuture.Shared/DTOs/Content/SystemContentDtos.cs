namespace MyMassFuture.Shared.DTOs.Content;

/// <summary>
/// What <c>POST /console/system-content/seed</c> did: when it ran, how many rows it added in all, and one line for each kind it
/// added rows to ("Email templates: 2 added."). Nothing missing gives <c>Added</c> 0 and no changes.
/// </summary>
public sealed record SeedSystemContentResultDto(DateTime SeededAt, int Added, IReadOnlyList<string> Changes);
