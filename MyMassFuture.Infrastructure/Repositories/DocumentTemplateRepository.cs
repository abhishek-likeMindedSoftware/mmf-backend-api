using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.DocumentTemplates;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IDocumentTemplateRepository"/>
public sealed class DocumentTemplateRepository : IDocumentTemplateRepository
{
    private readonly MyMassFutureDbContext _db;

    public DocumentTemplateRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<DocumentTemplateRow>> ListAsync(CancellationToken cancellationToken) =>
        await _db.DocumentTemplates.AsNoTracking()
            .OrderBy(t => t.Code).ThenBy(t => t.Language).ThenByDescending(t => t.Version)
            .Select(Row())
            .ToListAsync(cancellationToken);

    public Task<DocumentTemplateRow?> GetRowAsync(Guid id, CancellationToken cancellationToken) =>
        _db.DocumentTemplates.AsNoTracking().Where(t => t.Id == id).Select(Row()).FirstOrDefaultAsync(cancellationToken);

    public Task<DocumentTemplate?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        _db.DocumentTemplates.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public Task<DocumentTemplate?> FindByStatusAsync(string code, string language, PublishStatus status, CancellationToken cancellationToken) =>
        _db.DocumentTemplates.FirstOrDefaultAsync(t => t.Code == code && t.Language == language && t.Status == status, cancellationToken);

    public async Task<int> NextVersionAsync(string code, string language, CancellationToken cancellationToken) =>
        (await _db.DocumentTemplates.Where(t => t.Code == code && t.Language == language).MaxAsync(t => (int?)t.Version, cancellationToken) ?? 0) + 1;

    public void Add(DocumentTemplate template) => _db.DocumentTemplates.Add(template);

    public void Remove(DocumentTemplate template) => _db.DocumentTemplates.Remove(template);

    /// <summary>The list row, with the display names of the uploader (the creating user; null for the seed) and the publisher.</summary>
    private Expression<Func<DocumentTemplate, DocumentTemplateRow>> Row() => t => new DocumentTemplateRow(
        t.Id,
        t.Code,
        t.Language,
        t.Title,
        t.FileName,
        t.StorageKey,
        t.Version,
        t.Status,
        t.CreatedAt,
        _db.AppUsers.Where(u => u.Id == t.CreatedById).Select(u => u.DisplayName).FirstOrDefault(),
        t.PublishedAt,
        t.PublishedByUserName == null
            ? null
            : _db.AppUsers.Where(u => u.UserName == t.PublishedByUserName).Select(u => u.DisplayName).FirstOrDefault() ?? t.PublishedByUserName,
        t.PlaceholdersJson);
}
