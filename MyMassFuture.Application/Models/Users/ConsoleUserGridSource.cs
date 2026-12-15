using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Models.Users;

/// <summary>
/// The query row of the Users grid: one console account with its role keys and college, every column one SQL
/// expression (the roles an EXISTS subquery when filtered). The grid turns a page of these into <c>ConsoleUserDto</c>.
/// </summary>
public sealed class ConsoleUserGridSource
{
    public Guid Id { get; init; }
    public string UserName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string FirstName { get; init; } = string.Empty;
    public string LastName { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string? PhoneNumber { get; init; }
    public IEnumerable<string> Roles { get; init; } = [];
    public string? InstitutionCode { get; init; }
    public string? InstitutionShortName { get; init; }
    public string? InstitutionSlug { get; init; }
    public InstitutionSegment? InstitutionSegment { get; init; }
    public bool IsActive { get; init; }
    public bool MustChangePassword { get; init; }
    public DateTime? LastSignInAt { get; init; }
}
