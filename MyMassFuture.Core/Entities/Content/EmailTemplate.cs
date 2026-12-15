namespace MyMassFuture.Core.Entities;

/// <summary>A versioned email in one language, with <c>{{merge_fields}}</c>. Unique on (Code, Language, Version).</summary>
public class EmailTemplate : VersionedContent
{
    /// <summary><c>claim_confirmation</c>, <c>deadline_reminder</c>, <c>guardian_invite</c>, <c>document_returned</c>, <c>new_message</c>, <c>new_offer</c>.</summary>
    public string Code { get; set; } = string.Empty;

    public string Language { get; set; } = "en";
    public string Subject { get; set; } = string.Empty;
    public string BodyHtml { get; set; } = string.Empty;
}
