namespace MyMassFuture.Application.Common;

/// <summary>Content block keys (02-data-model.md section 9, ContentBlock).</summary>
public static class ContentBlockKeys
{
    public const string LandingFaq = "landing_faq";
    public const string WelcomeIntro = "welcome_intro";
    public const string ClaimNextSteps = "claim_next_steps";
    public const string PlannerDisclaimer = "planner_disclaimer";
    public const string HelpFaq = "help_faq";
}

/// <summary>Claim acknowledgment codes (STUDENT_GUARDIAN_PORTAL_PLAN.md section 10.6).</summary>
public static class AcknowledgmentCodes
{
    public const string EnrollIntent = "ENROLL_INTENT";
    public const string OneClaim = "ONE_CLAIM";
    public const string InfoAccurate = "INFO_ACCURATE";
}

/// <summary>Claim consent codes (STUDENT_GUARDIAN_PORTAL_PLAN.md section 10.6).</summary>
public static class ConsentCodes
{
    public const string ShareWithInstitution = "SHARE_WITH_INSTITUTION";
    public const string GuardianConsent = "GUARDIAN_CONSENT";
}

/// <summary>
/// The <c>LookupCategory</c> codes the code refers to (02-data-model.md section 1). The lists themselves, their names and
/// whether they are active are data in the LookupCategories table; staff add new ones in Reference Data.
/// </summary>
public static class LookupCategories
{
    // System lists: the code depends on them (LookupCategory.IsSystem), so they stay active.
    public const string Priority = "Priority";
    public const string Relationship = "Relationship";
    public const string Language = "Language";
    public const string WithdrawReason = "WithdrawReason";
    public const string CorrectionReason = "CorrectionReason";

    // Choice lists for profile questions (02-data-model.md section 12, ProfileQuestion.ChoiceCategory).
    public const string SupportNeeds = "SupportNeeds";
    public const string ContactTime = "ContactTime";
    public const string InterestArea = "InterestArea";
    public const string UmlOrientation = "UmlOrientation";
    public const string CollegePriority = "CollegePriority";
}

/// <summary>Identity question codes (02-data-model.md section 3, IdentityQuestion).</summary>
public static class IdentityQuestionCodes
{
    public const string HighSchool = "HIGH_SCHOOL";
    public const string MiddleSchool = "MIDDLE_SCHOOL";
    public const string GraduationYear = "GRAD_YEAR";
    public const string Street = "STREET";
    public const string City = "CITY";
    public const string PhoneLast4 = "PHONE_LAST4";
}
