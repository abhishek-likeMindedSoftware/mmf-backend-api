namespace MyMassFuture.Core.Entities;

/// <summary>A question in the identity question pool. The right answer comes from the student's record.</summary>
public class IdentityQuestion : BaseEntity
{
    /// <summary>HIGH_SCHOOL, STREET, MIDDLE_SCHOOL, PHONE_LAST4, GRAD_YEAR, CITY. Unique.</summary>
    public string Code { get; set; } = string.Empty;

    public string Prompt { get; set; } = string.Empty;

    /// <summary>The Student field used for the right answer.</summary>
    public string SourceField { get; set; } = string.Empty;

    /// <summary>At least one per set must be true.</summary>
    public bool IsSchoolHistory { get; set; }

    /// <summary>SameDistrictHighSchools, SameCityStreets, NearbyMiddleSchools, RandomDigits, AdjacentYears, NearbyCities.</summary>
    public string DistractorRule { get; set; } = string.Empty;

    /// <summary>4, plus "None of these".</summary>
    public int ChoiceCount { get; set; } = 4;

    public bool IsActive { get; set; } = true;
}
