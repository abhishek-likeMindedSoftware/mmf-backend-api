using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Content;

// The console contract for content blocks, acknowledgments, consents and email templates (DHE_CONSOLE_PLAN.md section 8.2).

/// <summary>The content types as they appear in the route (<c>/console/content/{type}</c>).</summary>
public static class ContentTypes
{
    public const string Blocks = "blocks";
    public const string Acknowledgments = "acknowledgments";
    public const string Consents = "consents";
    public const string EmailTemplates = "email-templates";

    public static readonly IReadOnlyList<string> All = [Blocks, Acknowledgments, Consents, EmailTemplates];
}

/// <summary>How a body is written: Markdown (content blocks), HTML (email templates) or plain text (acknowledgments, consents).</summary>
public static class ContentFormats
{
    public const string Markdown = "markdown";
    public const string Html = "html";
    public const string Text = "text";
}

/// <summary>
/// One version of a content item. <see cref="Key"/> is the block key or the template code. Acknowledgments and consents
/// have no language of their own and are always <c>en</c>; their <see cref="Title"/> is the text, an email template's is the subject.
/// </summary>
public class ContentRowDto
{
    public Guid Id { get; init; }
    public string Key { get; init; } = string.Empty;
    public string Language { get; init; } = string.Empty;
    public int Version { get; init; }
    public PublishStatus Status { get; init; }
    public string? Title { get; init; }
    public DateTime? PublishedAt { get; init; }
    public string? PublishedBy { get; init; }
    public DateTime UpdatedAt { get; init; }
}

/// <summary>One version with its body, the merge fields its type allows, the item's other languages and the caller's actions.</summary>
public sealed class ContentDetailDto : ContentRowDto
{
    /// <summary><see cref="ContentFormats"/>.</summary>
    public string Format { get; init; } = ContentFormats.Text;

    public string Body { get; init; } = string.Empty;

    /// <summary>Email templates only.</summary>
    public string? Subject { get; init; }

    /// <summary>Content blocks only.</summary>
    public string? Page { get; init; }

    /// <summary>Acknowledgments only.</summary>
    public bool? IsRequired { get; init; }

    /// <summary>Acknowledgments only: the position in the claim's agreements step (lowest first).</summary>
    public int? SortOrder { get; init; }

    /// <summary>Consents only.</summary>
    public ConsentParty? AppliesTo { get; init; }

    /// <summary>Consents only.</summary>
    public bool? Under18Only { get; init; }

    /// <summary>The <c>{{merge_fields}}</c> the type allows, without the braces.</summary>
    public IReadOnlyList<string> MergeFields { get; init; } = [];

    /// <summary>The other languages the item has a version in (content blocks and email templates).</summary>
    public IReadOnlyList<string> OtherLanguages { get; init; } = [];

    /// <summary>Edit, NewVersion, Publish, Translate.</summary>
    public IReadOnlyList<ActionStateDto> Actions { get; init; } = [];
}

/// <summary>
/// A draft's new values. The fields that apply depend on the type: content blocks use title, page and body; acknowledgments
/// body and isRequired; consents body, appliesTo and under18Only; email templates subject and body.
/// </summary>
public sealed record UpdateContentRequest(
    string Body,
    string? Title = null,
    string? Subject = null,
    string? Page = null,
    bool? IsRequired = null,
    ConsentParty? AppliesTo = null,
    bool? Under18Only = null,
    int? SortOrder = null);

/// <summary>
/// A new item's first draft (acknowledgments and email templates). An acknowledgment's <see cref="Code"/> is lowercase letters,
/// digits and underscores and never changes; a null <see cref="SortOrder"/> puts it last. An email template's code is one of
/// the system codes (<c>GET /console/content/email-templates/codes</c>), with a <see cref="Language"/> it has no version in yet
/// and a <see cref="Subject"/>.
/// </summary>
public sealed record CreateContentRequest(
    string Code,
    string Body,
    bool? IsRequired = null,
    int? SortOrder = null,
    string? Language = null,
    string? Subject = null);

/// <summary>A code the system uses for a type, when it is used, and the languages that already have a version of it.</summary>
public sealed record ContentCodeDto(string Code, string Description, IReadOnlyList<string> Languages);

/// <summary>The language of the new draft (a code from the Language lookup list).</summary>
public sealed record TranslateContentRequest(string Language);

/// <summary>Unsaved text to render with Maya's data.</summary>
public sealed record ContentPreviewRequest(string Type, string Body, string Language, string? Subject = null);

/// <summary>The rendered preview: the subject as plain text (email templates) and the body as HTML.</summary>
public sealed record ContentPreviewDto(string? Subject, string Html);
