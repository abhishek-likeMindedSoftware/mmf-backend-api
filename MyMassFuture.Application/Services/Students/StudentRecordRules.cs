using System.ComponentModel.DataAnnotations;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Application.Services.Students;

/// <summary>
/// The checks a staff-entered school record shares, Add student (<see cref="StudentManageService"/>) and Edit record
/// (<see cref="Student360Service"/>): the request's own attributes, a date of birth in the past and a known state.
/// </summary>
internal static class StudentRecordRules
{
    /// <summary>Every problem with <paramref name="request"/> by camel-case field name; empty when there is none.</summary>
    public static Dictionary<string, string[]> Check(object request, DateOnly? dateOfBirth, string state, DateOnly today)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true);
        var problems = results
            .SelectMany(r => r.MemberNames.DefaultIfEmpty(string.Empty).Select(name => (Name: CamelCase(name), Message: r.ErrorMessage ?? "The value is not valid.")))
            .GroupBy(p => p.Name)
            .ToDictionary(g => g.Key, g => g.Select(p => p.Message).ToArray());

        if (dateOfBirth is { } birth && (birth > today || birth.Year < StudentManageLimits.FirstBirthYear))
        {
            Add(problems, "dateOfBirth", "The date of birth is not valid.");
        }

        if (!UsStates.All.Contains(state.Trim().ToUpperInvariant()) && !problems.ContainsKey("state"))
        {
            Add(problems, "state", "The state must be a two-letter code such as MA.");
        }

        return problems;
    }

    public static void Add(Dictionary<string, string[]> problems, string field, string message) =>
        problems[field] = problems.TryGetValue(field, out var existing) ? [.. existing, message] : [message];

    /// <summary>Blank text is null; anything else is trimmed.</summary>
    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string CamelCase(string name) => name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];
}
