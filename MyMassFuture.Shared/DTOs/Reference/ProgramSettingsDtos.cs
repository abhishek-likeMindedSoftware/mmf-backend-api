namespace MyMassFuture.Shared.DTOs.Reference;

// Program Settings (DHE_CONSOLE_PLAN.md section 8.3 "Settings and reference data", GET and PUT /console/settings). The rules
// are in ProgramSettingsService; the limits below are mirrored by the console's form (features/rules/programSettings.ts).

/// <summary>The settings a Program Administrator changes: the body of <see cref="UpdateSettingsRequest"/>.</summary>
public class ProgramSettingsValues
{
    /// <summary>Claims a student can hold at once: 1 ("Only one"), 2 to <see cref="ProgramSettingLimits.MaxActiveClaimsMax"/> (a custom number), or null ("Many", no limit).</summary>
    public int? MaxActiveClaims { get; set; }

    public bool AllowChangeSelection { get; set; }

    /// <summary>Students can withdraw a submitted claim themselves, until the change-selection deadline.</summary>
    public bool AllowWithdrawal { get; set; }

    /// <summary>A student who withdrew can claim a spot at another college.</summary>
    public bool AllowClaimAfterWithdrawal { get; set; }

    /// <summary>Deadline reminders on or off.</summary>
    public bool RemindersEnabled { get; set; }

    public bool GuardianConsentRequiredUnder18 { get; set; }

    /// <summary>Days before a deadline when reminders go out, for example 30, 14, 3, 0. Saved largest first.</summary>
    public int[] ReminderDaysBeforeDeadline { get; set; } = [];

    public int FindRecordMaxAttempts { get; set; }

    public int IdentityQuestionsPerSet { get; set; }

    public int IdentityMaxFailedSets { get; set; }

    public int InviteExpiryDays { get; set; }

    public int DeliveryMaxAttempts { get; set; }

    public int UploadMaxMegabytes { get; set; }

    /// <summary>Lower-case file extensions without the dot, from <see cref="ProgramSettingLimits.SupportedUploadTypes"/>.</summary>
    public string[] AllowedUploadTypes { get; set; } = [];

    public string SupportPhone { get; set; } = string.Empty;

    public string SupportEmail { get; set; } = string.Empty;

    /// <summary>The settings (by their camelCase names here, such as <c>maxActiveClaims</c>) that are still working assumptions.</summary>
    public string[] AssumptionFields { get; set; } = [];
}

/// <summary>The program's settings with who changed them last.</summary>
public sealed class ProgramSettingsDto : ProgramSettingsValues
{
    /// <summary>UTC. Null before the settings were ever saved (the defaults from 02-data-model.md are shown).</summary>
    public DateTime? UpdatedAt { get; set; }

    /// <summary>The name of the user who changed the settings last; "System" for the seed. Null before the first save.</summary>
    public string? UpdatedBy { get; set; }
}

/// <summary>PUT /console/settings: every setting and the reason the audit log keeps.</summary>
public sealed class UpdateSettingsRequest
{
    public ProgramSettingsValues? Settings { get; set; }

    public string Reason { get; set; } = string.Empty;
}

/// <summary>The ranges a setting may take (checked by ProgramSettingsService, mirrored by the console form).</summary>
public static class ProgramSettingLimits
{
    /// <summary>
    /// The claims a student can hold at once when a number is set (null means no limit). The database keeps one claim in progress
    /// per student and one open claim per college (02-data-model.md, Claim); the count itself is checked by the claim service.
    /// </summary>
    public const int MaxActiveClaimsMin = 1;
    public const int MaxActiveClaimsMax = 10;

    public const int ReminderDayMax = 365;
    public const int ReminderDaysMaxCount = 8;

    public const int FindRecordMaxAttemptsMin = 1;
    public const int FindRecordMaxAttemptsMax = 10;

    /// <summary>At least two questions, one of them about school history (03-business-rules.md section 1.3).</summary>
    public const int IdentityQuestionsPerSetMin = 2;
    public const int IdentityQuestionsPerSetMax = 6;

    public const int IdentityMaxFailedSetsMin = 1;
    public const int IdentityMaxFailedSetsMax = 10;

    public const int InviteExpiryDaysMin = 1;
    public const int InviteExpiryDaysMax = 365;

    public const int DeliveryMaxAttemptsMin = 1;
    public const int DeliveryMaxAttemptsMax = 10;

    public const int UploadMaxMegabytesMin = 1;
    public const int UploadMaxMegabytesMax = 25;

    /// <summary>Matches <c>ProgramSetting.SupportPhone</c> string(20).</summary>
    public const int SupportPhoneMax = 20;

    /// <summary>Matches <c>ProgramSetting.SupportEmail</c> string(150).</summary>
    public const int SupportEmailMax = 150;

    /// <summary>Digits with spaces, dots, hyphens and brackets, optionally starting with + or "(": 7 to 20 characters.</summary>
    public const string SupportPhonePattern = @"^\+?[0-9(][0-9 ().-]{5,18}[0-9]$";

    /// <summary>
    /// The file types the upload check can recognize by their signature as well as their extension (03-business-rules.md
    /// section 9), in the order the console lists them.
    /// </summary>
    public static readonly IReadOnlyList<string> SupportedUploadTypes = ["pdf", "jpg", "jpeg", "png", "heic", "tif", "tiff", "docx"];
}
