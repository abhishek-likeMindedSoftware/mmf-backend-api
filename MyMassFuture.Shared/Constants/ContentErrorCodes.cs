namespace MyMassFuture.Shared.Constants;

/// <summary>Content error codes (DHE_CONSOLE_PLAN.md section 8.5).</summary>
public static class ContentErrorCodes
{
    /// <summary>Only a draft can be changed or published.</summary>
    public const string NotDraft = "CONTENT_NOT_DRAFT";

    /// <summary>A draft of this key (and language) already exists.</summary>
    public const string DraftExists = "CONTENT_DRAFT_EXISTS";

    /// <summary>Only the Published version can be retired.</summary>
    public const string NotPublished = "CONTENT_NOT_PUBLISHED";

    /// <summary>A new item's code is already used by another item of the type.</summary>
    public const string KeyExists = "CONTENT_KEY_EXISTS";

    /// <summary>The key already has a version in that language.</summary>
    public const string TranslationExists = "CONTENT_TRANSLATION_EXISTS";

    /// <summary>The text uses a <c>{{merge_field}}</c> the content type does not allow (the names are in <c>data.fields</c>).</summary>
    public const string MergeFieldUnknown = "CONTENT_MERGE_FIELD_UNKNOWN";
}
