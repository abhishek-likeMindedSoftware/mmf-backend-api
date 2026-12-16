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
}
