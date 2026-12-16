using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Models.Students;

/// <summary>
/// The flat query row of the Students grid: every column as one SQL expression, so filters, sorts, counts and
/// groups translate. The grid turns a page of these into <c>StudentRowDto</c>.
/// </summary>
public sealed class StudentGridSource
{
    public Guid Id { get; init; }
    public string LastName { get; init; } = string.Empty;
    public string FirstName { get; init; } = string.Empty;
    public string? PreferredName { get; init; }
    public string Sasid { get; init; } = string.Empty;
    public string SasidLast4 { get; init; } = string.Empty;
    public string? Email { get; init; }
    public string? MobilePhone { get; init; }
    public string HighSchool { get; init; } = string.Empty;
    public string District { get; init; } = string.Empty;
    public int ClassYear { get; init; }
    public LinkStatus LinkStatus { get; init; }
    public int OfferCount { get; init; }
    public string? ClaimNumber { get; init; }
    public ClaimStatus? ClaimStatus { get; init; }
    public DateTime? LastActivityAt { get; init; }
}
