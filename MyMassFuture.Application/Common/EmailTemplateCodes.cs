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

    /// <summary>
    /// Every code the system sends, with when it is sent, in the order the console lists them. A new email template can only
    /// use one of these codes: a template with any other code would never be sent.
    /// </summary>
    public static readonly IReadOnlyList<SystemTemplateCode> All =
    [
        new(ClaimConfirmation, "Sent to a student when they claim a spot."),
        new(DeadlineReminder, "Reminds a student to claim a spot before the deadline."),
        new(LinkInvitation, "Invites a student to link their MyMassFuture record."),
        new(GuardianInvite, "Invites a parent or guardian to follow a student's offers."),
        new(GuardianConsent, "Asks a registered parent or guardian to consent to a claim."),
        new(GuardianInviteConsent, "Asks a new parent or guardian to register, then consent to a claim."),
        new(DocumentReturned, "Tells a student that a document they uploaded needs a change."),
        new(NewMessage, "Tells a student they have a new message from DHE."),
        new(NewOffer, "Tells a student they have a new offer."),
        new(VerifyEmail, "Asks a new account holder to confirm their email address."),
        new(PasswordReset, "Sends a link to reset a password."),
    ];
}

/// <summary>A template code the system uses, and when it is used, for the console's New template choices.</summary>
public sealed record SystemTemplateCode(string Code, string Description);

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
