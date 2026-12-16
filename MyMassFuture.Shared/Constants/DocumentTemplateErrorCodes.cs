namespace MyMassFuture.Shared.Constants;

/// <summary><c>errorCode</c> values of the console Document templates endpoints (DHE_CONSOLE_PLAN.md sections 8.3 and 8.5).</summary>
public static class DocumentTemplateErrorCodes
{
    /// <summary>The upload is not a readable Word file (.docx).</summary>
    public const string NotDocx = "TEMPLATE_NOT_DOCX";

    /// <summary>The upload is larger than 10 MB.</summary>
    public const string TooLarge = "TEMPLATE_TOO_LARGE";

    /// <summary>Publish on a version that is not a Draft.</summary>
    public const string NotDraft = "TEMPLATE_NOT_DRAFT";

    /// <summary>Publish on a draft whose file has placeholders the template code does not allow (the list is in <c>data</c>).</summary>
    public const string UnknownPlaceholder = "TEMPLATE_UNKNOWN_PLACEHOLDER";

    /// <summary>The PDF preview could not be created.</summary>
    public const string RenderFailed = "TEMPLATE_RENDER_FAILED";
}
