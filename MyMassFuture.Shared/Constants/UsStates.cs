namespace MyMassFuture.Shared.Constants;

/// <summary>The two-letter codes of the 50 states and DC (profile-question-types.md section 2, Address).</summary>
public static class UsStates
{
    public static readonly IReadOnlyList<string> Codes =
    [
        "AL", "AK", "AZ", "AR", "CA", "CO", "CT", "DE", "DC", "FL", "GA", "HI", "ID", "IL", "IN", "IA", "KS",
        "KY", "LA", "ME", "MD", "MA", "MI", "MN", "MS", "MO", "MT", "NE", "NV", "NH", "NJ", "NM", "NY", "NC",
        "ND", "OH", "OK", "OR", "PA", "RI", "SC", "SD", "TN", "TX", "UT", "VT", "VA", "WA", "WV", "WI", "WY",
    ];

    public static readonly IReadOnlySet<string> All = new HashSet<string>(Codes, StringComparer.Ordinal);
}
