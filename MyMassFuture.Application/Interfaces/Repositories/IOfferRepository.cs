using MyMassFuture.Core.Entities;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>Loads and adds the rows behind "My offers", explore and the cost planner. Saving is the service's job (<c>IUnitOfWork</c>).</summary>
public interface IOfferRepository
{
    Task<Term?> GetCurrentTermAsync(CancellationToken cancellationToken);

    /// <summary>The student's offers that are not superseded or withdrawn, with college, program, costs and aid. Not tracked.</summary>
    Task<IReadOnlyList<Offer>> GetStudentOffersAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>Saved flag, note and view times per offer id. Not tracked.</summary>
    Task<IReadOnlyDictionary<Guid, OfferStudentAction>> GetActionsAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>Tracked, so the service can change it.</summary>
    Task<OfferStudentAction?> FindActionAsync(Guid studentId, Guid offerId, CancellationToken cancellationToken);

    void AddAction(OfferStudentAction action);

    /// <summary>The student's Submitted, Delivered and Acknowledged claims, with their colleges. Not tracked.</summary>
    Task<IReadOnlyList<Claim>> GetActiveClaimsAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>Program Settings "Active claims per student" (null is no limit); the default before the settings are first saved.</summary>
    Task<int?> GetMaxActiveClaimsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The "Students can claim again after withdrawing" setting (true before the settings are first saved), whether the student has a
    /// claim in progress or claimed (Draft, Submitted, Delivered or Acknowledged), and whether they withdrew a claim, in the term. The two
    /// claim facts are only looked up when the setting is off.
    /// </summary>
    Task<(bool AllowClaimAfterWithdrawal, bool HasOpenClaim, bool HasWithdrawnClaim)> GetClaimAgainFactsAsync(Guid studentId, Guid termId, CancellationToken cancellationToken);

    Task<Student?> GetStudentAsync(Guid studentId, CancellationToken cancellationToken);

    Task<StudentPreference?> GetPreferenceAsync(Guid studentId, CancellationToken cancellationToken);

    Task<bool> HasViewEventSinceAsync(Guid studentId, Guid offerId, DateTime sinceUtc, CancellationToken cancellationToken);

    void AddEvent(ClaimEvent claimEvent);

    void AddThread(MessageThread thread);

    /// <summary>Participating colleges with their programs. Not tracked.</summary>
    Task<IReadOnlyList<Institution>> GetInstitutionsAsync(CancellationToken cancellationToken);

    Task<AffordabilityPlan?> FindPlanAsync(Guid studentId, Guid offerId, CancellationToken cancellationToken);

    void AddPlan(AffordabilityPlan plan);
}
