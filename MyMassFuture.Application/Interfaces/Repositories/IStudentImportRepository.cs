using MyMassFuture.Core.Entities;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>What the student import needs besides <see cref="IInvitationRepository"/>: schools, DESE keys and adding records.</summary>
public interface IStudentImportRepository
{
    /// <summary>The id of each active high school by DESE code.</summary>
    Task<Dictionary<string, Guid>> FindHighSchoolIdsAsync(IReadOnlyCollection<string> deseOrgCodes, CancellationToken cancellationToken);

    /// <summary>Which student holds each of these DESE record keys.</summary>
    Task<List<(Guid StudentId, string DeseRecordId)>> FindDeseRecordOwnersAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken);

    void Add(Student student);
}
