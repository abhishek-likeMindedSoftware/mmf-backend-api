using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Students;

/// <summary>A row of the Students grid (<c>GET /api/console/students</c>), as <c>StudentRowDto</c> in console-types.ts.</summary>
public sealed class StudentRowDto
{
    public Guid Id { get; init; }
    public string LastName { get; init; } = string.Empty;
    public string FirstName { get; init; } = string.Empty;
    public string? PreferredName { get; init; }
    public string SasidLast4 { get; init; } = string.Empty;
    public string? Email { get; init; }
    public string? MobilePhone { get; init; }
    public string HighSchool { get; init; } = string.Empty;
    public string District { get; init; } = string.Empty;
    public int ClassYear { get; init; }
    public LinkStatus LinkStatus { get; init; }
    public int OfferCount { get; init; }

    /// <summary>The student's latest claim that is not withdrawn; null when there is none.</summary>
    public StudentClaimDto? Claim { get; init; }

    /// <summary>The latest claim event or the link time; null when neither exists.</summary>
    public DateTime? LastActivityAt { get; init; }
}

public sealed record StudentClaimDto(string ClaimNumber, ClaimStatus Status);
