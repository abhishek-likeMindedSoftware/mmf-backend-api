using MyMassFuture.Core.Entities;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>Student link invitations and the contact import. Everything returned is tracked; the service saves.</summary>
public interface IInvitationRepository
{
    Task<List<Student>> FindStudentsAsync(IReadOnlyCollection<Guid> studentIds, CancellationToken cancellationToken);

    /// <summary>Tracked, with the linked account (<see cref="Student.User"/>), so a name change can reach it.</summary>
    Task<List<Student>> FindStudentsBySasidAsync(IReadOnlyCollection<string> sasids, CancellationToken cancellationToken);

    /// <summary>Which student holds each of these email addresses.</summary>
    Task<List<(Guid StudentId, string Email)>> FindStudentEmailsAsync(IReadOnlyCollection<string> emails, CancellationToken cancellationToken);

    /// <summary>The addresses among these that already have an account.</summary>
    Task<List<string>> FindAccountEmailsAsync(IReadOnlyCollection<string> emails, CancellationToken cancellationToken);

    /// <summary>Invitations of these students that were not accepted or revoked.</summary>
    Task<List<StudentInvitation>> FindOpenAsync(IReadOnlyCollection<Guid> studentIds, CancellationToken cancellationToken);

    /// <summary>With its student.</summary>
    Task<StudentInvitation?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    void Add(StudentInvitation invitation);
}
