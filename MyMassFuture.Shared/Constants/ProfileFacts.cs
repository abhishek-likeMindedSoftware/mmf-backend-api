namespace MyMassFuture.Shared.Constants;

/// <summary>
/// The facts that rules, Display questions and Calculations may read (profile-question-types.md section 5), besides
/// <c>answer:&lt;questionKey&gt;</c>. Missing facts are null.
/// </summary>
public static class ProfileFacts
{
    public const string StudentIsUnder18 = "student.isUnder18";
    public const string StudentGraduationYear = "student.graduationYear";
    public const string StudentState = "student.state";
    public const string StudentFirstName = "student.firstName";
    public const string StudentLastName = "student.lastName";
    public const string StudentFullName = "student.fullName";
    public const string StudentDateOfBirth = "student.dateOfBirth";
    public const string StudentHighSchool = "student.highSchool";
    public const string GuardianFullName = "guardian.fullName";
    public const string ClaimInstitutionCode = "claim.institutionCode";
    public const string ClaimHousingInterest = "claim.housingInterest";

    public static readonly IReadOnlySet<string> Known = new HashSet<string>(StringComparer.Ordinal)
    {
        StudentIsUnder18, StudentGraduationYear, StudentState, StudentFirstName, StudentLastName, StudentFullName,
        StudentDateOfBirth, StudentHighSchool, GuardianFullName, ClaimInstitutionCode, ClaimHousingInterest,
    };

    /// <summary>The names a Signature may be matched against (<c>matchFact</c>).</summary>
    public static readonly IReadOnlySet<string> SignatureNames = new HashSet<string>(StringComparer.Ordinal) { StudentFullName, GuardianFullName };
}
