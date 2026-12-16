using System.Net;
using Markdig;
using MyMassFuture.Application.Common;
using MyMassFuture.Shared.DTOs.Content;

namespace MyMassFuture.Application.Services.Content;

/// <summary>
/// Renders content with merge field values to HTML (DHE_CONSOLE_PLAN.md section 8.3, Content editor preview). Values are
/// HTML-encoded wherever the result is HTML (02-data-model.md section 9). Markdown is rendered with raw HTML turned off,
/// so a content block cannot carry its own markup or scripts.
/// </summary>
internal static class ContentRenderer
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().DisableHtml().Build();

    /// <summary>
    /// The rendered subject (plain text) and body (HTML). A field with no value shows as <c>[field_name]</c>, so the
    /// preview shows where the value goes.
    /// </summary>
    public static ContentPreviewDto Render(string format, string body, string? subject, IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(values);
        static string Missing(string name) => $"[{name}]";

        var html = format switch
        {
            ContentFormats.Markdown => Markdown.ToHtml(MergeFields.Render(body, values, htmlEncode: true, Missing), Pipeline),
            ContentFormats.Html => MergeFields.Render(body, values, htmlEncode: true, Missing),
            ContentFormats.Text => Paragraphs(MergeFields.Render(body, values, htmlEncode: false, Missing)),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown content format."),
        };

        var renderedSubject = subject is null ? null : MergeFields.Render(subject, values, htmlEncode: false, Missing);
        return new ContentPreviewDto(renderedSubject, html);
    }

    /// <summary>Plain text as encoded paragraphs: a blank line starts a new paragraph, a single line break is kept.</summary>
    private static string Paragraphs(string text)
    {
        var paragraphs = text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => $"<p>{WebUtility.HtmlEncode(p).Replace("\n", "<br>", StringComparison.Ordinal)}</p>");
        return string.Concat(paragraphs);
    }
}
