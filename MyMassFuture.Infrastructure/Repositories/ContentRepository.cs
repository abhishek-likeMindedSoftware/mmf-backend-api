using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.Content;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IContentRepository"/>
public sealed class ContentRepository : IContentRepository
{
    private readonly MyMassFutureDbContext _db;

    public ContentRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    // At most one Published version per code and language (filtered unique index UX_EmailTemplates_Published).
    public Task<EmailTemplateView?> GetPublishedEmailTemplateAsync(string code, string language, CancellationToken cancellationToken) =>
        _db.EmailTemplates
            .AsNoTracking()
            .Where(t => t.Code == code && t.Language == language && t.Status == PublishStatus.Published)
            .Select(t => new EmailTemplateView(t.Subject, t.BodyHtml))
            .FirstOrDefaultAsync(cancellationToken);
}
