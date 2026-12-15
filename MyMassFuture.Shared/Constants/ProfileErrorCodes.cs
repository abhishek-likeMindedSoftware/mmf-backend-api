namespace MyMassFuture.Shared.Constants;

/// <summary>Profile template error codes (DHE_CONSOLE_PLAN.md section 8.5).</summary>
public static class ProfileErrorCodes
{
    public const string TemplateCodeTaken = "PROFILE_TEMPLATE_CODE_TAKEN";
    public const string TemplateNotDraft = "PROFILE_TEMPLATE_NOT_DRAFT";
    public const string TemplateDraftExists = "PROFILE_TEMPLATE_DRAFT_EXISTS";
    public const string TemplateInvalid = "PROFILE_TEMPLATE_INVALID";
    public const string TemplateLastDefault = "PROFILE_TEMPLATE_LAST_DEFAULT";
    public const string KeyTaken = "PROFILE_KEY_TAKEN";
    public const string SectionTooDeep = "PROFILE_SECTION_TOO_DEEP";
    public const string QuestionInUse = "PROFILE_QUESTION_IN_USE";
}
