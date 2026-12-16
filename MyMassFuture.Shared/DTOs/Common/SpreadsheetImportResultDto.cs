using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Shared.DTOs.Common;

/// <summary>What a spreadsheet import did: rows added, rows changed, and the rows left out with the reason.</summary>
public sealed record SpreadsheetImportResultDto(int Created, int Updated, IReadOnlyList<SkippedItemDto> Skipped);
