namespace MyMassFuture.Shared.Constants;

/// <summary>
/// Cross-cutting <c>errorCode</c> values. Feature codes (OFFER_*, CLAIM_* and so on) are added next to
/// their service, using the names in STUDENT_GUARDIAN_PORTAL_PLAN.md section 8.5 and DHE_CONSOLE_PLAN.md section 8.
/// </summary>
public static class ErrorCodes
{
    public const string ValidationFailed = "VALIDATION_FAILED";
    public const string NotFound = "NOT_FOUND";
    public const string Forbidden = "FORBIDDEN";
    public const string ReasonRequired = "REASON_REQUIRED";
    /// <summary>A resolution note that is missing or outside its length limits.</summary>
    public const string NoteRequired = "NOTE_REQUIRED";
    public const string PreviewReadOnly = "PREVIEW_READ_ONLY";

    /// <summary>A grid export would hold more rows than the export limit (DHE_CONSOLE_PLAN.md section 8.1).</summary>
    public const string ExportTooLarge = "EXPORT_TOO_LARGE";
}
