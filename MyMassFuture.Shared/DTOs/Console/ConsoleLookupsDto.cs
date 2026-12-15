using MyMassFuture.Shared.DTOs.Common;

namespace MyMassFuture.Shared.DTOs.Console;

/// <summary><c>GET /api/console/lookups</c>: the console's pick lists.</summary>
public sealed record ConsoleLookupsDto(
    IReadOnlyList<InstitutionRef> Institutions,
    IReadOnlyList<TermRef> Terms,
    IReadOnlyList<ChoiceCategoryDto> ChoiceCategories,
    IReadOnlyList<UserRef> AssignableUsers);

/// <summary>A LookupValue category that choice questions take their choices from.</summary>
public sealed record ChoiceCategoryDto(string Code, string Name, IReadOnlyList<ChoiceDto> Choices);

public sealed record ChoiceDto(string Code, string Label);
