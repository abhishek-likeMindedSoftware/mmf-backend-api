namespace MyMassFuture.Application.Common;

/// <summary>Email template codes (02-data-model.md section 9, EmailTemplate).</summary>
public static class EmailTemplateCodes
{
    public const string ClaimConfirmation = "claim_confirmation";
    public const string DeadlineReminder = "deadline_reminder";
    public const string LinkInvitation = "link_invitation";
    public const string GuardianInvite = "guardian_invite";
    public const string GuardianConsent = "guardian_consent";
    /// <summary>One email for a guardian who is new: register in the portal, then give consent.</summary>
    public const string GuardianInviteConsent = "guardian_invite_consent";
    public const string DocumentReturned = "document_returned";
    public const string NewMessage = "new_message";
    public const string NewOffer = "new_offer";
    public const string VerifyEmail = "verify_email";
    public const string PasswordReset = "password_reset";
}

/// <summary>Merge field names used in email templates.</summary>
public static class EmailMergeFields
{
    public const string DisplayName = "display_name";
    public const string ActionLink = "action_link";
    public const string PreferredName = "preferred_name";
    public const string Institution = "institution";
    public const string ClaimNumber = "claim_number";
    public const string Deadline = "deadline";
    public const string Program = "program";
    public const string PortalLink = "portal_link";
}
