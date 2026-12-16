namespace MyMassFuture.Shared.Constants;

// The fixed vocabularies of the three Rules sets in the console (DHE_CONSOLE_PLAN.md section 11, /rules/*): field policies,
// identity questions and task templates (02-data-model.md sections 2, 3 and 7). The console mirrors these lists in
// FrontendConsole/src/features/rules/ruleSets.ts.

/// <summary><c>FieldPolicy.EntityName</c> and <c>FieldPolicy.Section</c> values.</summary>
public static class FieldPolicyValues
{
    public const string Student = "Student";
    public const string StudentPreference = "StudentPreference";
    public const string Guardian = "Guardian";

    public const string IdentitySection = "Identity";
    public const string SchoolSection = "School";
    public const string ContactSection = "Contact";
    public const string PreferencesSection = "Preferences";

    public static readonly IReadOnlyList<string> Entities = [Student, StudentPreference, Guardian];

    public static readonly IReadOnlyList<string> Sections = [IdentitySection, SchoolSection, ContactSection, PreferencesSection];
}

/// <summary>
/// The student fields an identity question can take its right answer from, and the distractor rule that goes with each
/// (03-business-rules.md section 1.3: distractors are real reference data of the same kind).
/// </summary>
public static class IdentityQuestionSources
{
    public const string HighSchool = "HighSchool";
    public const string MiddleSchoolName = "MiddleSchoolName";
    public const string GraduationYear = "GraduationYear";
    public const string AddressLine1 = "AddressLine1";
    public const string City = "City";
    public const string MobilePhone = "MobilePhone";

    public const string SameDistrictHighSchools = "SameDistrictHighSchools";
    public const string NearbyMiddleSchools = "NearbyMiddleSchools";
    public const string AdjacentYears = "AdjacentYears";
    public const string SameCityStreets = "SameCityStreets";
    public const string NearbyCities = "NearbyCities";
    public const string RandomDigits = "RandomDigits";

    /// <summary>The fewest and most choices a question shows, before "None of these".</summary>
    public const int MinChoiceCount = 3;
    public const int MaxChoiceCount = 6;

    /// <summary>Each source field and the one distractor rule that gives choices of the same kind.</summary>
    public static readonly IReadOnlyDictionary<string, string> DistractorRuleBySource = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [HighSchool] = SameDistrictHighSchools,
        [MiddleSchoolName] = NearbyMiddleSchools,
        [GraduationYear] = AdjacentYears,
        [AddressLine1] = SameCityStreets,
        [City] = NearbyCities,
        [MobilePhone] = RandomDigits,
    };
}

/// <summary>The merge fields a task template title may use (02-data-model.md section 7, TaskTemplate.Title).</summary>
public static class TaskTemplateMergeFields
{
    public const string Institution = "{{institution}}";

    public static readonly IReadOnlyList<string> All = [Institution];
}
