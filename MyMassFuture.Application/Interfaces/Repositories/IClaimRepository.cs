using MyMassFuture.Application.Models.Claims;
using MyMassFuture.Core.Entities;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>Loads and adds the rows behind a student's claim. Saving is the service's job (<c>IUnitOfWork</c>).</summary>
public interface IClaimRepository
{
    Task<Term?> GetCurrentTermAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The student's claim in progress (Draft) when there is one, otherwise their newest active claim; tracked, with college, offer,
    /// program, term and what they accepted.
    /// </summary>
    Task<Claim?> GetCurrentAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>The student's claim in progress (Draft), tracked and loaded like <see cref="GetCurrentAsync"/>; null when none. There is at most one.</summary>
    Task<Claim?> GetDraftAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>The student's Submitted, Delivered and Acknowledged claims, read-only, with their colleges, oldest first.</summary>
    Task<IReadOnlyList<Claim>> GetActiveClaimsAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>The student's submitted claim (Submitted, Delivered or Acknowledged; newest first), read-only, with college, program and term; null when none.</summary>
    Task<Claim?> FindSubmittedAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>The student's claim with that number (any status), tracked, loaded like <see cref="GetCurrentAsync"/>. Null for another student's claim.</summary>
    Task<Claim?> FindAsync(Guid studentId, string claimNumber, CancellationToken cancellationToken);

    /// <summary>The student's offer at a college, tracked, with the college and its programs. Null if the student has none.</summary>
    Task<Offer?> FindOfferAsync(Guid studentId, string institutionSlug, CancellationToken cancellationToken);

    /// <summary>Tracked, so step 4 can update the profile.</summary>
    Task<Student?> FindStudentAsync(Guid studentId, CancellationToken cancellationToken);

    Task<ProgramSetting> GetSettingsAsync(CancellationToken cancellationToken);

    /// <summary>True when the student has a Withdrawn claim in the term.</summary>
    Task<bool> HasWithdrawnClaimAsync(Guid studentId, Guid termId, CancellationToken cancellationToken);

    /// <summary>The Published version of every acknowledgment, in order.</summary>
    Task<IReadOnlyList<AcknowledgmentTemplate>> GetPublishedAcknowledgmentsAsync(CancellationToken cancellationToken);

    /// <summary>The Published version of one consent code.</summary>
    Task<ConsentTemplate?> GetPublishedConsentAsync(string code, CancellationToken cancellationToken);

    /// <summary>The student's Active guardian, if any (first invited).</summary>
    Task<GuardianAccess?> GetUsableGuardianAccessAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>The newest guardian consent request on a claim, or null.</summary>
    Task<ConsentRequest?> GetLatestConsentRequestAsync(Guid claimId, CancellationToken cancellationToken);

    /// <summary>Next claim number for the term, for example <c>DA-2027-000123</c>. Never reused.</summary>
    Task<string> NextClaimNumberAsync(Term term, CancellationToken cancellationToken);

    /// <summary>The claim's answers to the college's questions, tracked.</summary>
    Task<List<ProfileAnswer>> GetAnswersAsync(Guid claimId, CancellationToken cancellationToken);

    /// <summary>The summary row of the claim's answers, tracked.</summary>
    Task<ProfileSubmission?> FindSubmissionAsync(Guid claimId, CancellationToken cancellationToken);

    void AddAnswer(ProfileAnswer answer);

    void RemoveAnswer(ProfileAnswer answer);

    /// <summary>Removes a program choice the student dropped in step 2 (a soft delete on save).</summary>
    void RemoveProgramChoice(ClaimProgram choice);

    void AddSubmission(ProfileSubmission submission);

    void Add(Claim claim);

    /// <summary>Removes a draft with what hangs off it: its answers, and the Activity events keep their text but lose the link to the claim.</summary>
    Task RemoveDraftAsync(Claim claim, CancellationToken cancellationToken);

    void AddEvent(ClaimEvent claimEvent);

    void AddNotification(Notification notification);

    /// <summary>The console Claims grid source: every submitted claim (drafts excluded) as a flat no-tracking row. The caller scopes it to a college.</summary>
    IQueryable<ClaimGridSource> GridRows();

    /// <summary>A submitted claim by number with its student, offer, college, program, term, acknowledgments, consents, events and deliveries (tracked, so it can be acknowledged or withdrawn); null when unknown or still a draft.</summary>
    Task<Claim?> FindForConsoleAsync(string claimNumber, CancellationToken cancellationToken);
}
