using MyMassFuture.Shared.DTOs.Common;

namespace MyMassFuture.Shared.DTOs.Console;

/// <summary><c>GET /api/console/lookups</c>: the console's pick lists.</summary>
public sealed record ConsoleLookupsDto(
    IReadOnlyList<InstitutionRef> Institutions,
    IReadOnlyList<TermRef> Terms,
    IReadOnlyList<ChoiceCategoryDto> ChoiceCategories,
    IReadOnlyList<UserRef> AssignableUsers);

/// <summary>An active LookupCategory with its active values; choice questions name it by <paramref name="Code"/>.</summary>
public sealed record ChoiceCategoryDto(string Code, string Name, IReadOnlyList<ChoiceDto> Choices);

public sealed record ChoiceDto(string Code, string Label);
