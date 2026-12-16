using MyMassFuture.Application.Models.Merge;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>
/// The student data that fills merge fields, shared by content previews and document template previews, so both read the same
/// student, claim and offer the same way.
/// </summary>
public interface IMergeSourceRepository
{
    /// <summary>
    /// The merge data of the student whose account has <paramref name="email"/>, or null when there is none (no tracking,
    /// projected, a fixed number of queries).
    /// </summary>
    Task<MergeSource?> GetByEmailAsync(string email, CancellationToken cancellationToken);

    /// <summary>
    /// The merge data of one student for a real letter: with <paramref name="claimId"/>, that claim and its offer; with
    /// <paramref name="offerId"/>, that offer and no claim. Null when the student, claim or offer is not this student's.
    /// </summary>
    Task<MergeSource?> GetForStudentAsync(Guid studentId, Guid? claimId, Guid? offerId, CancellationToken cancellationToken);

    /// <summary>The claims and live offers of a student that letters can be about.</summary>
    Task<LetterSubjects> GetLetterSubjectsAsync(Guid studentId, CancellationToken cancellationToken);
}
