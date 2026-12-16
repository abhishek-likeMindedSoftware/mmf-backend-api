using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Models.DocumentTemplates;

/// <summary>An uploaded DOCX as the controller received it. The caller owns and disposes <see cref="Content"/>.</summary>
public sealed record DocumentTemplateUpload(string FileName, long Length, string Code, string Language, string Title, Stream Content);

/// <summary>A document template version as the console reads it, with the display names of who uploaded and published it.</summary>
public sealed record DocumentTemplateRow(
    Guid Id,
    string Code,
    string Language,
    string Title,
    string FileName,
    string StorageKey,
    int Version,
    PublishStatus Status,
    DateTime UploadedAt,
    string? UploadedBy,
    DateTime? PublishedAt,
    string? PublishedBy,
    string PlaceholdersJson);
