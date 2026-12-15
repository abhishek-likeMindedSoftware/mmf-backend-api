using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>Onboarding choices, one per student: priorities, interest areas and housing interest.</summary>
public class StudentPreference : BaseEntity
{
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    /// <summary>LookupValue (Priority) codes: Cost, DistanceFromHome, Housing, ProgramFit, Size, Transfer.</summary>
    public string? Priority1Code { get; set; }
    public string? Priority2Code { get; set; }
    public string? Priority3Code { get; set; }

    /// <summary>Many-to-many through the join table <c>StudentInterestAreas</c>.</summary>
    public ICollection<InterestArea> InterestAreas { get; set; } = [];

    /// <summary>The regions the student would like to study in: <see cref="Region"/> names, comma separated.</summary>
    public string? RegionsCsv { get; set; }

    public HousingInterest HousingInterest { get; set; } = HousingInterest.Undecided;

    /// <summary>0 to 3.</summary>
    public int OnboardingStep { get; set; }

    public DateTime? OnboardingCompletedAt { get; set; }

    /// <summary>Shows a reminder card on Home.</summary>
    public DateTime? OnboardingSkippedAt { get; set; }
}
