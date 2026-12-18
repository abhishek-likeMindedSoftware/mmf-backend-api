using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IInvitationRepository"/>
public sealed class InvitationRepository : IInvitationRepository
{
    private readonly MyMassFutureDbContext _db;

    public InvitationRepository(MyMassFutureDbContext db) => _db = db;

    public Task<List<Student>> FindStudentsAsync(IReadOnlyCollection<Guid> studentIds, CancellationToken cancellationToken) =>
        _db.Students.Where(s => studentIds.Contains(s.Id)).ToListAsync(cancellationToken);

    public Task<List<Student>> FindStudentsBySasidAsync(IReadOnlyCollection<string> sasids, CancellationToken cancellationToken) =>
        _db.Students.Include(s => s.User).Where(s => sasids.Contains(s.Sasid)).ToListAsync(cancellationToken);

    public async Task<List<(Guid StudentId, string Email)>> FindStudentEmailsAsync(
        IReadOnlyCollection<string> emails, CancellationToken cancellationToken)
    {
        var rows = await _db.Students.AsNoTracking()
            .Where(s => s.Email != null && emails.Contains(s.Email.ToLower()))
            .Select(s => new { s.Id, s.Email })
            .ToListAsync(cancellationToken);
        return rows.Select(r => (r.Id, r.Email!.ToLowerInvariant())).ToList();
    }

    public Task<List<string>> FindAccountEmailsAsync(IReadOnlyCollection<string> emails, CancellationToken cancellationToken) =>
        _db.AppUsers.AsNoTracking().Where(u => emails.Contains(u.Email)).Select(u => u.Email).ToListAsync(cancellationToken);

    public Task<List<StudentInvitation>> FindOpenAsync(IReadOnlyCollection<Guid> studentIds, CancellationToken cancellationToken) =>
        _db.StudentInvitations
            .Where(i => studentIds.Contains(i.StudentId) && i.AcceptedAt == null && i.RevokedAt == null)
            .ToListAsync(cancellationToken);

    public Task<StudentInvitation?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        _db.StudentInvitations.Include(i => i.Student).FirstOrDefaultAsync(i => i.TokenHash == tokenHash, cancellationToken);

    public void Add(StudentInvitation invitation) => _db.StudentInvitations.Add(invitation);
}
