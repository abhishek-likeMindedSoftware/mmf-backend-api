using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.DocumentTemplates;

// The console contract for DOCX document templates (DHE_CONSOLE_PLAN.md sections 8.2 and 8.3 "Document templates").

/// <summary>
/// One version of a DOCX letter template. <see cref="UnknownPlaceholders"/> lists the <c>[placeholders]</c> in the file that the
/// template code does not allow; publish is blocked while it is not empty. Actions: Download, Preview, Publish.
/// </summary>
public sealed record DocumentTemplateDto(
    Guid Id,
    string Code,
    string Language,
    string Title,
    string FileName,
    int Version,
    PublishStatus Status,
    DateTime UploadedAt,
    string UploadedBy,
    DateTime? PublishedAt,
    string? PublishedBy,
    IReadOnlyList<string> UnknownPlaceholders,
    IReadOnlyList<ActionStateDto> Actions);

/// <summary>One allowed placeholder: the name written in square brackets, what it holds, and its value for Maya Santos.</summary>
public sealed record MergeFieldDto(string Placeholder, string Description, string Sample);

/// <summary>The allowed placeholders of one template code.</summary>
public sealed record MergeFieldsDto(string Code, IReadOnlyList<MergeFieldDto> Fields);
