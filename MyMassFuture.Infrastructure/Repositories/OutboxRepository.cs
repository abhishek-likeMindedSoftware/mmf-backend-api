using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.Demo;
using MyMassFuture.Infrastructure.Data;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IOutboxRepository"/>
public sealed class OutboxRepository : IOutboxRepository
{
    private const int SasidSuffixLength = 4;

    private readonly MyMassFutureDbContext _db;

    public OutboxRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public IQueryable<OutboxGridSource> GridRows() =>
        _db.OutboxMessages.AsNoTracking().Select(m => new OutboxGridSource
        {
            Id = m.Id,
            Channel = m.Channel,
            To = m.To,
            Subject = m.Subject,
            Body = m.Body,
            TemplateCode = m.TemplateCode,
            StudentId = m.StudentId,
            StudentFirstName = m.Student == null ? null : m.Student.FirstName,
            StudentLastName = m.Student == null ? null : m.Student.LastName,
            StudentPreferredName = m.Student == null ? null : m.Student.PreferredName,
            SasidLast4 = m.Student == null ? null
                : m.Student.Sasid.Length > SasidSuffixLength ? m.Student.Sasid.Substring(m.Student.Sasid.Length - SasidSuffixLength)
                : m.Student.Sasid,
            SentAt = m.SentAt,
        });

    public Task<OutboxGridSource?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        GridRows().FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
}
