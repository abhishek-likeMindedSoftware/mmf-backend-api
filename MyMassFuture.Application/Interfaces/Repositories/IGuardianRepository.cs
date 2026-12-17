using MyMassFuture.Core.Entities;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>Guardian invitations, their secure-link tokens and consent requests (E21, E22). Saving is the service's job (<c>IUnitOfWork</c>).</summary>
public interface IGuardianRepository
{
    /// <summary>A student's invitations (revoked ones too), newest first, with the guardian row.</summary>
    Task<List<GuardianAccess>> ListAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>One of the student's invitations, tracked, with the guardian row; null when it is not theirs.</summary>
    Task<GuardianAccess?> FindForStudentAsync(Guid studentId, Guid accessId, CancellationToken cancellationToken);

    /// <summary>An invitation by id, tracked, with the guardian and the student; the family session uses it on every request.</summary>
    Task<GuardianAccess?> FindAsync(Guid accessId, CancellationToken cancellationToken);

    /// <summary>The invitation that owns this link token (by hash), tracked, with the guardian and the student.</summary>
    Task<GuardianAccess?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>The consent request that owns this link token (by hash), tracked, with its invitation, claim and consent wording.</summary>
    Task<ConsentRequest?> FindRequestByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>Whether the student already has a live (not revoked) invitation for this email.</summary>
    Task<bool> HasLiveInviteAsync(Guid studentId, string email, CancellationToken cancellationToken);

    /// <summary>The student's live (not revoked) invitation for this email, tracked, with the guardian row; null when there is none.</summary>
    Task<GuardianAccess?> FindLiveByEmailAsync(Guid studentId, string email, CancellationToken cancellationToken);

    /// <summary>A consent request of a claim, tracked, with the invitation, the guardian and the wording.</summary>
    Task<ConsentRequest?> FindRequestAsync(Guid claimId, Guid accessId, CancellationToken cancellationToken);

    Task<List<ConsentRequest>> ListRequestsForClaimAsync(Guid claimId, CancellationToken cancellationToken);

    /// <summary>Every consent request of a student (for the family plan and the console Guardians tab), newest first.</summary>
    Task<List<ConsentRequest>> ListRequestsForStudentAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>The published consent wording for a code.</summary>
    Task<ConsentTemplate?> GetPublishedConsentAsync(string code, CancellationToken cancellationToken);

    void AddGuardian(Guardian guardian);
    void AddAccess(GuardianAccess access);
    void AddRequest(ConsentRequest request);
    void AddConsent(ClaimConsent consent);
    void AddEvent(ClaimEvent claimEvent);
    void AddNotification(Notification notification);
}
