using MyMassFuture.Application.Models.Linking;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>Record linking: link attempts, candidates, identity question data (03-business-rules.md section 1).</summary>
public interface ILinkingRepository
{
    Task<LinkingSettings> GetSettingsAsync(CancellationToken cancellationToken);

    /// <summary>The student the account is linked to, or null.</summary>
    Task<Guid?> FindLinkedStudentIdAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Every student born on <paramref name="dateOfBirth"/> (names are compared by the caller).</summary>
    Task<IReadOnlyList<LinkCandidate>> GetCandidatesAsync(DateOnly dateOfBirth, CancellationToken cancellationToken);

    /// <summary>How many Find your record searches by the account found nothing (NoMatch or MultipleMatches).</summary>
    Task<int> CountFailedFindsAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The account's newest Matched search, or null.</summary>
    Task<LinkAttempt?> FindLatestMatchAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// The running failed set count for the account and student: the highest count on the account's identity question
    /// attempts for the student since the student was last unlocked.
    /// </summary>
    Task<int> GetFailedSetCountAsync(Guid userId, Guid studentId, CancellationToken cancellationToken);

    /// <summary>The attempt, tracked (an issued question set is updated with its result); null when unknown.</summary>
    Task<LinkAttempt?> FindAttemptAsync(Guid attemptId, CancellationToken cancellationToken);

    /// <summary>The ids of the account's attempts (to find their open work items).</summary>
    Task<IReadOnlyList<Guid>> GetAttemptIdsAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<IdentityQuestionView>> GetActiveQuestionsAsync(CancellationToken cancellationToken);

    Task<IdentityFacts?> GetIdentityFactsAsync(Guid studentId, CancellationToken cancellationToken);

    Task<DistractorPool> GetDistractorPoolAsync(IdentityFacts facts, int max, CancellationToken cancellationToken);

    /// <summary>The student, tracked; null when unknown.</summary>
    Task<Student?> FindStudentAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>The attempts about a student (as the candidate) or made by the accounts that tried to link to it, newest first.</summary>
    Task<IReadOnlyList<LinkAttemptDto>> GetStudentAttemptsAsync(Guid studentId, int max, CancellationToken cancellationToken);

    /// <summary>Every attempt by the account of <paramref name="attemptId"/>, newest first.</summary>
    Task<IReadOnlyList<LinkAttemptDto>> GetAccountAttemptsAsync(Guid attemptId, int max, CancellationToken cancellationToken);

    Task<LinkSummaryView?> GetSummaryAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>The account of the newest attempt about the student (as the candidate), or null.</summary>
    Task<Guid?> FindLatestAccountIdAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>The account's email, or null.</summary>
    Task<string?> GetAccountEmailAsync(Guid userId, CancellationToken cancellationToken);

    void Add(LinkAttempt attempt);

    void AddNotification(Notification notification);
}
