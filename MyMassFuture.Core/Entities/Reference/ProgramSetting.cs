namespace MyMassFuture.Core.Entities;

/// <summary>The program's settings: a single row, changed in the console with a reason.</summary>
public class ProgramSetting : BaseEntity
{
    /// <summary>
    /// How many claims a student can hold at once (Submitted, Delivered or Acknowledged): 1 is "Only one", a higher number is a
    /// custom limit, and null is "Many" (no limit). A student still has at most one claim in progress (Draft) at a time.
    /// </summary>
    public int? MaxActiveClaims { get; set; } = 1;
    public bool AllowChangeSelection { get; set; } = true;

    /// <summary>Students can withdraw a submitted claim themselves, until the change-selection deadline.</summary>
    public bool AllowWithdrawal { get; set; } = true;

    /// <summary>A student who withdrew (and did not change selection) can start a claim at another college.</summary>
    public bool AllowClaimAfterWithdrawal { get; set; } = true;

    /// <summary>Turns the deadline reminders (in the portal and by email) on or off.</summary>
    public bool RemindersEnabled { get; set; } = true;

    public bool GuardianConsentRequiredUnder18 { get; set; } = true;

    /// <summary>Comma-separated days, e.g. <c>30,14,3,0</c>.</summary>
    public string ReminderDaysBeforeDeadline { get; set; } = "30,14,3,0";

    public int FindRecordMaxAttempts { get; set; } = 2;
    public int IdentityQuestionsPerSet { get; set; } = 3;
    public int IdentityMaxFailedSets { get; set; } = 3;
    /// <summary>Days an unused invitation link (student link invitations and guardian invites) works.</summary>
    public int InviteExpiryDays { get; set; } = 90;
    public int DeliveryMaxAttempts { get; set; } = 5;
    public int UploadMaxMegabytes { get; set; } = 10;

    /// <summary>Comma-separated extensions, e.g. <c>pdf,jpg,jpeg,png</c>.</summary>
    public string AllowedUploadTypes { get; set; } = "pdf,jpg,jpeg,png";

    public string SupportPhone { get; set; } = string.Empty;
    public string SupportEmail { get; set; } = string.Empty;

    /// <summary>Comma-separated names of settings that are still working assumptions (FR 84.2).</summary>
    public string AssumptionFields { get; set; } = string.Empty;
}
