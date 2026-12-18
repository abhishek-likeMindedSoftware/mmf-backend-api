using MyMassFuture.Application.Models.Students;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>Student reads for the console.</summary>
public interface IStudentRepository
{
    /// <summary>
    /// The Students grid source: a no-tracking projection of every student, with the latest claim that is not
    /// withdrawn, the offer count and the last activity as correlated subqueries. The grid engine composes on it.
    /// </summary>
    IQueryable<StudentGridSource> GridRows();

    /// <summary>The Student 360 header and counts, or null when unknown.</summary>
    Task<Student360View?> Get360Async(Guid studentId, CancellationToken cancellationToken);

    /// <summary>The student's newest link invitation, or null when none was sent.</summary>
    Task<StudentInvitationView?> GetLatestInvitationAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>The work item student card, or null when unknown.</summary>
    Task<StudentCardView?> GetCardAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>Whether the student exists (and is not deleted).</summary>
    Task<bool> ExistsAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>The tracked student, for a change; null when unknown.</summary>
    Task<Student?> FindAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>The student's claims, newest first, each with its latest delivery status.</summary>
    Task<IReadOnlyList<ConsoleClaimRowDto>> GetClaimsAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>The student's guardian access rows, newest invite first; the relationship is still its lookup code.</summary>
    Task<IReadOnlyList<ConsoleGuardianAccessDto>> GetGuardianAccessesAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>
    /// One page of the audit entries about the student, newest first: the record itself and its offers, claims, guardian
    /// access, preferences, profile answers and repeatable entries (deleted ones included).
    /// </summary>
    Task<Paged<AuditEntryDto>> GetHistoryAsync(Guid studentId, int page, int pageSize, CancellationToken cancellationToken);

    /// <summary>One page of the emails sent about the student (the send log), newest first.</summary>
    Task<Paged<NotificationLogEntryDto>> GetNotificationLogAsync(Guid studentId, int page, int pageSize, CancellationToken cancellationToken);

    /// <summary>One logged email of the student with its body, or null when it is not about this student.</summary>
    Task<NotificationLogDetailDto?> GetNotificationLogEntryAsync(Guid studentId, Guid logId, CancellationToken cancellationToken);

    /// <summary>Whether the student has a claim that is not withdrawn.</summary>
    Task<bool> HasActiveClaimAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>Every offer of the student, tracked, with its cost and aid lines.</summary>
    Task<IReadOnlyList<Offer>> FindOffersForUpdateAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>Removes the student and the offers with their cost and aid (a soft delete on save).</summary>
    void RemoveWithOffers(Student student, IEnumerable<Offer> offers);
}
