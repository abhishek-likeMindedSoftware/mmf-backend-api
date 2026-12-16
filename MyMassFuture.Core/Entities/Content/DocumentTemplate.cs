namespace MyMassFuture.Core.Entities;

/// <summary>
/// A versioned DOCX letter template with <c>[Placeholder]</c> fields, rendered to PDF with DevExpress
/// (MASTER_PLAN.md section 10.1). Unique on (Code, Language, Version).
/// </summary>
public class DocumentTemplate : VersionedContent
{
    /// <summary><c>claim_receipt</c>, <c>offer_letter</c>, <c>withdrawal_confirmation</c>.</summary>
    public string Code { get; set; } = string.Empty;

    public string Language { get; set; } = "en";
    public string Title { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;

    /// <summary>The DOCX in <c>IFileStorage</c>.</summary>
    public string StorageKey { get; set; } = string.Empty;

    /// <summary>
    /// JSON array of the distinct <c>[placeholder]</c> names found in the DOCX when it was uploaded (body, headers, footers and
    /// text boxes), so the list and publish can tell the unknown ones without opening the file again.
    /// </summary>
    public string PlaceholdersJson { get; set; } = "[]";
}
