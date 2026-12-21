using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.Claims;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IClaimRepository"/>
public sealed class ClaimRepository : IClaimRepository
{
    private static readonly List<ClaimStatus> SubmittedStatuses = [ClaimStatus.Submitted, ClaimStatus.Delivered, ClaimStatus.Acknowledged];
    private static readonly List<ClaimStatus> OpenStatuses = [ClaimStatus.Draft, ClaimStatus.Submitted, ClaimStatus.Delivered, ClaimStatus.Acknowledged];
    private static readonly List<ClaimStatus> ActiveStatuses = [ClaimStatus.Submitted, ClaimStatus.Delivered, ClaimStatus.Acknowledged];

    // A constant (no user input); SqlQueryRaw needs the scalar column named Value.
    private const string NextNumberSql = "SELECT NEXT VALUE FOR [" + MyMassFutureDbContext.ClaimNumberSequence + "] AS [Value]";

    private readonly MyMassFutureDbContext _db;

    public ClaimRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public Task<Term?> GetCurrentTermAsync(CancellationToken cancellationToken) =>
        _db.Terms.AsNoTracking().OrderByDescending(t => t.IsCurrent).ThenByDescending(t => t.StartDate).FirstOrDefaultAsync(cancellationToken);

    public Task<Claim?> GetCurrentAsync(Guid studentId, CancellationToken cancellationToken) =>
        Loaded().Where(c => c.StudentId == studentId && OpenStatuses.Contains(c.Status))
            .OrderByDescending(c => c.Status == ClaimStatus.Draft).ThenByDescending(c => c.LastSavedAt).FirstOrDefaultAsync(cancellationToken);

    public Task<Claim?> GetDraftAsync(Guid studentId, CancellationToken cancellationToken) =>
        Loaded().FirstOrDefaultAsync(c => c.StudentId == studentId && c.Status == ClaimStatus.Draft, cancellationToken);

    public async Task<IReadOnlyList<Claim>> GetActiveClaimsAsync(Guid studentId, CancellationToken cancellationToken) =>
        await _db.Claims.AsNoTracking().Include(c => c.Institution)
            .Where(c => c.StudentId == studentId && ActiveStatuses.Contains(c.Status))
            .OrderBy(c => c.SubmittedAt).ToListAsync(cancellationToken);

    public Task<Claim?> FindSubmittedAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Claims.AsNoTracking()
            .Include(c => c.Institution)
            .Include(c => c.Program)
            .Include(c => c.ProgramChoices).ThenInclude(p => p.Program)
            .Include(c => c.Term)
            .Where(c => c.StudentId == studentId && SubmittedStatuses.Contains(c.Status))
            .OrderByDescending(c => c.SubmittedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<Claim?> FindAsync(Guid studentId, string claimNumber, CancellationToken cancellationToken) =>
        Loaded().FirstOrDefaultAsync(c => c.StudentId == studentId && c.ClaimNumber == claimNumber, cancellationToken);

    public Task<Offer?> FindOfferAsync(Guid studentId, string institutionSlug, CancellationToken cancellationToken) =>
        _db.Offers
            .Include(o => o.Institution).ThenInclude(i => i.Programs).ThenInclude(p => p.InterestArea)
            .Include(o => o.Program).ThenInclude(p => p!.InterestArea)
            .Include(o => o.Term)
            .Include(o => o.Cost)
            .Where(o => o.StudentId == studentId && o.Institution.Slug == institutionSlug && o.Status != OfferStatus.Superseded && o.Status != OfferStatus.Withdrawn)
            .OrderByDescending(o => o.IssuedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<Student?> FindStudentAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Students.FirstOrDefaultAsync(s => s.Id == studentId, cancellationToken);

    public async Task<ProgramSetting> GetSettingsAsync(CancellationToken cancellationToken) =>
        await _db.ProgramSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken) ?? new ProgramSetting();

    public Task<bool> HasWithdrawnClaimAsync(Guid studentId, Guid termId, CancellationToken cancellationToken) =>
        _db.Claims.AsNoTracking().AnyAsync(c => c.StudentId == studentId && c.TermId == termId && c.Status == ClaimStatus.Withdrawn, cancellationToken);

    public async Task<IReadOnlyList<AcknowledgmentTemplate>> GetPublishedAcknowledgmentsAsync(CancellationToken cancellationToken) =>
        await _db.AcknowledgmentTemplates.AsNoTracking().Where(t => t.Status == PublishStatus.Published).OrderBy(t => t.SortOrder).ToListAsync(cancellationToken);

    public Task<ConsentTemplate?> GetPublishedConsentAsync(string code, CancellationToken cancellationToken) =>
        _db.ConsentTemplates.AsNoTracking().Where(t => t.Code == code && t.Status == PublishStatus.Published).OrderByDescending(t => t.Version).FirstOrDefaultAsync(cancellationToken);

    public Task<GuardianAccess?> GetUsableGuardianAccessAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.GuardianAccesses.AsNoTracking().Include(a => a.Guardian)
            .Where(a => a.StudentId == studentId && (a.Status == GuardianAccessStatus.Active || a.Status == GuardianAccessStatus.Invited) && a.GuardianId != null)
            .OrderBy(a => a.InvitedAt).FirstOrDefaultAsync(cancellationToken);

    public Task<ConsentRequest?> GetLatestConsentRequestAsync(Guid claimId, CancellationToken cancellationToken) =>
        _db.ConsentRequests.AsNoTracking().Where(r => r.ClaimId == claimId).OrderByDescending(r => r.RequestedAt).FirstOrDefaultAsync(cancellationToken);

    public async Task<string> NextClaimNumberAsync(Term term, CancellationToken cancellationToken)
    {
        int next;
        if (_db.Database.IsSqlServer())
        {
            // ToListAsync, not SingleAsync: SingleAsync wraps the query in a sub-select, and SQL Server does not allow NEXT VALUE FOR there.
            next = (await _db.Database.SqlQueryRaw<int>(NextNumberSql).ToListAsync(cancellationToken)).Single();
        }
        else
        {
            // Other providers (SQLite in the service tests): one more than the highest number saved or waiting to be saved.
            var numbers = await _db.Claims.IgnoreQueryFilters().Select(c => c.ClaimNumber).ToListAsync(cancellationToken);
            numbers.AddRange(_db.ChangeTracker.Entries<Claim>().Where(e => e.State == EntityState.Added).Select(e => e.Entity.ClaimNumber));
            next = numbers.Select(n => int.TryParse(n[(n.LastIndexOf('-') + 1)..], out var v) ? v : 0).DefaultIfEmpty(0).Max() + 1;
        }

        return $"DA-{term.StartDate.Year}-{next:D6}";
    }

    public Task<List<ProfileAnswer>> GetAnswersAsync(Guid claimId, CancellationToken cancellationToken) =>
        _db.ProfileAnswers.Where(a => a.ClaimId == claimId).ToListAsync(cancellationToken);

    public Task<ProfileSubmission?> FindSubmissionAsync(Guid claimId, CancellationToken cancellationToken) =>
        _db.ProfileSubmissions.FirstOrDefaultAsync(s => s.ClaimId == claimId, cancellationToken);

    public void AddAnswer(ProfileAnswer answer) => _db.ProfileAnswers.Add(answer);

    public void RemoveAnswer(ProfileAnswer answer) => _db.ProfileAnswers.Remove(answer);

    public void RemoveProgramChoice(ClaimProgram choice) => _db.ClaimPrograms.Remove(choice);

    public void AddSubmission(ProfileSubmission submission) => _db.ProfileSubmissions.Add(submission);

    public void Add(Claim claim) => _db.Claims.Add(claim);

    public async Task RemoveDraftAsync(Claim claim, CancellationToken cancellationToken)
    {
        foreach (var claimEvent in await _db.ClaimEvents.Where(e => e.ClaimId == claim.Id).ToListAsync(cancellationToken)) claimEvent.ClaimId = null;
        _db.ProfileAnswers.RemoveRange(await _db.ProfileAnswers.Where(a => a.ClaimId == claim.Id).ToListAsync(cancellationToken));
        _db.ProfileSubmissions.RemoveRange(await _db.ProfileSubmissions.Where(s => s.ClaimId == claim.Id).ToListAsync(cancellationToken));
        _db.Claims.Remove(claim);
    }

    public void AddEvent(ClaimEvent claimEvent) => _db.ClaimEvents.Add(claimEvent);

    public void AddNotification(Notification notification) => _db.Notifications.Add(notification);

    public IQueryable<ClaimGridSource> GridRows() =>
        _db.Claims.AsNoTracking()
            .Where(c => c.SubmittedAt != null)
            .Select(c => new ClaimGridSource
            {
                Id = c.Id,
                ClaimNumber = c.ClaimNumber,
                StudentId = c.StudentId,
                StudentLastName = c.Student.LastName,
                StudentFirstName = c.Student.FirstName,
                Sasid = c.Student.Sasid,
                SasidLast4 = c.Student.Sasid.Length > 4 ? c.Student.Sasid.Substring(c.Student.Sasid.Length - 4) : c.Student.Sasid,
                HighSchool = c.Student.HighSchool.Name,
                InstitutionId = c.InstitutionId,
                Institution = c.Institution.ShortName,
                Program = c.Program == null ? null : c.Program.Name,
                ProgramUndecided = c.ProgramUndecided,
                Housing = c.HousingInterest,
                Status = c.Status,
                RequiresGuardianConsent = c.RequiresGuardianConsent,
                SubmittedAt = c.SubmittedAt,
            });

    public Task<Claim?> FindForConsoleAsync(string claimNumber, CancellationToken cancellationToken) =>
        _db.Claims
            .Include(c => c.Student).ThenInclude(s => s.HighSchool)
            .Include(c => c.Offer)
            .Include(c => c.Institution)
            .Include(c => c.Program)
            .Include(c => c.ProgramChoices).ThenInclude(p => p.Program)
            .Include(c => c.Term)
            .Include(c => c.Acknowledgments).ThenInclude(a => a.AcknowledgmentTemplate)
            .Include(c => c.Consents).ThenInclude(a => a.ConsentTemplate)
            .Include(c => c.Events)
            .Include(c => c.Deliveries)
            .AsSplitQuery()
            .FirstOrDefaultAsync(c => c.ClaimNumber == claimNumber && c.SubmittedAt != null, cancellationToken);

    private IQueryable<Claim> Loaded() =>
        _db.Claims
            .Include(c => c.Offer).ThenInclude(o => o.Cost)
            .Include(c => c.Offer).ThenInclude(o => o.Program).ThenInclude(p => p!.InterestArea)
            .Include(c => c.Institution).ThenInclude(i => i.Programs).ThenInclude(p => p.InterestArea)
            .Include(c => c.Program)
            .Include(c => c.ProgramChoices).ThenInclude(p => p.Program)
            .Include(c => c.Term)
            .Include(c => c.Acknowledgments).ThenInclude(a => a.AcknowledgmentTemplate)
            .Include(c => c.Consents).ThenInclude(a => a.ConsentTemplate)
            .Include(c => c.Deliveries)
            .AsSplitQuery();
}
