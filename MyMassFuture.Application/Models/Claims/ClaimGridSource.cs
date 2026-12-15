using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Models.Claims;

/// <summary>The flat query row of the console Claims grid: every column as one SQL expression. Only submitted claims (drafts are the student's own).</summary>
public sealed class ClaimGridSource
{
    public Guid Id { get; init; }
    public string ClaimNumber { get; init; } = string.Empty;
    public Guid StudentId { get; init; }
    public string StudentLastName { get; init; } = string.Empty;
    public string StudentFirstName { get; init; } = string.Empty;
    public string Sasid { get; init; } = string.Empty;
    public string SasidLast4 { get; init; } = string.Empty;
    public string HighSchool { get; init; } = string.Empty;
    public Guid InstitutionId { get; init; }
    public string Institution { get; init; } = string.Empty;
    public string? Program { get; init; }
    public bool ProgramUndecided { get; init; }
    public HousingInterest? Housing { get; init; }
    public ClaimStatus Status { get; init; }
    public bool RequiresGuardianConsent { get; init; }
    public DateTime? SubmittedAt { get; init; }
}
