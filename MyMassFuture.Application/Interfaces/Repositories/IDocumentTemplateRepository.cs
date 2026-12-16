using MyMassFuture.Application.Models.DocumentTemplates;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>DOCX document templates (02-data-model.md section 9). Preview data comes from <see cref="IMergeSourceRepository"/>.</summary>
public interface IDocumentTemplateRepository
{
    /// <summary>Every version, by code, language and newest version first (no tracking).</summary>
    Task<IReadOnlyList<DocumentTemplateRow>> ListAsync(CancellationToken cancellationToken);

    /// <summary>One version for the list (no tracking), or null.</summary>
    Task<DocumentTemplateRow?> GetRowAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>One version, tracked for a change.</summary>
    Task<DocumentTemplate?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The version of <paramref name="code"/> and <paramref name="language"/> in <paramref name="status"/>, tracked, or null.</summary>
    Task<DocumentTemplate?> FindByStatusAsync(string code, string language, PublishStatus status, CancellationToken cancellationToken);

    /// <summary>One more than the highest version of the code and language.</summary>
    Task<int> NextVersionAsync(string code, string language, CancellationToken cancellationToken);

    void Add(DocumentTemplate template);

    void Remove(DocumentTemplate template);
}
