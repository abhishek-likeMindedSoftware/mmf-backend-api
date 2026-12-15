using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.Linking;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Students;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="ILinkingRepository"/>
public sealed class LinkingRepository : ILinkingRepository
{
    private const int SasidSuffixLength = 4;
    private const char CodeSeparator = ',';

    private readonly MyMassFutureDbContext _db;

    public LinkingRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public async Task<LinkingSettings> GetSettingsAsync(CancellationToken cancellationToken)
    {
        var settings = await _db.ProgramSettings.AsNoTracking()
            .Select(s => new LinkingSettings(s.FindRecordMaxAttempts, s.IdentityQuestionsPerSet, s.IdentityMaxFailedSets))
            .FirstOrDefaultAsync(cancellationToken);
        if (settings is not null)
        {
            return settings;
        }

        // No settings row yet: the entity's defaults (02-data-model.md section 1).
        var defaults = new ProgramSetting();
        return new LinkingSettings(defaults.FindRecordMaxAttempts, defaults.IdentityQuestionsPerSet, defaults.IdentityMaxFailedSets);
    }

    public Task<Guid?> FindLinkedStudentIdAsync(Guid userId, CancellationToken cancellationToken) =>
        _db.Students.AsNoTracking().Where(s => s.UserId == userId).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<LinkCandidate>> GetCandidatesAsync(DateOnly dateOfBirth, CancellationToken cancellationToken) =>
        await _db.Students.AsNoTracking()
            .Where(s => s.DateOfBirth == dateOfBirth)
            .Select(s => new LinkCandidate(s.Id, s.FirstName, s.LastName, s.LinkStatus, s.UserId, s.IsActive))
            .ToListAsync(cancellationToken);

    public Task<int> CountFailedFindsAsync(Guid userId, CancellationToken cancellationToken) =>
        _db.LinkAttempts.CountAsync(
            a => a.UserId == userId && a.Step == LinkStep.FindRecord && (a.Result == LinkResult.NoMatch || a.Result == LinkResult.MultipleMatches),
            cancellationToken);

    public Task<LinkAttempt?> FindLatestMatchAsync(Guid userId, CancellationToken cancellationToken) =>
        _db.LinkAttempts.AsNoTracking()
            .Where(a => a.UserId == userId && a.Step == LinkStep.FindRecord && a.Result == LinkResult.Matched)
            .OrderByDescending(a => a.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<int> GetFailedSetCountAsync(Guid userId, Guid studentId, CancellationToken cancellationToken)
    {
        var unlockedAt = await _db.LinkAttempts.AsNoTracking()
            .Where(a => a.CandidateStudentId == studentId && a.Result == LinkResult.Unlocked)
            .MaxAsync(a => (DateTime?)a.CreatedAt, cancellationToken);
        return await _db.LinkAttempts.AsNoTracking()
            .Where(a => a.UserId == userId && a.CandidateStudentId == studentId && a.Step == LinkStep.VerifyIdentity
                        && a.Result != LinkResult.Unlocked && (unlockedAt == null || a.CreatedAt > unlockedAt))
            .MaxAsync(a => (int?)a.FailedSetCount, cancellationToken) ?? 0;
    }

    public Task<LinkAttempt?> FindAttemptAsync(Guid attemptId, CancellationToken cancellationToken) =>
        _db.LinkAttempts.FirstOrDefaultAsync(a => a.Id == attemptId, cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetAttemptIdsAsync(Guid userId, CancellationToken cancellationToken) =>
        await _db.LinkAttempts.AsNoTracking().Where(a => a.UserId == userId).Select(a => a.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<IdentityQuestionView>> GetActiveQuestionsAsync(CancellationToken cancellationToken) =>
        await _db.IdentityQuestions.AsNoTracking()
            .Where(q => q.IsActive)
            .OrderBy(q => q.Code)
            .Select(q => new IdentityQuestionView(q.Code, q.Prompt, q.SourceField, q.IsSchoolHistory, q.DistractorRule, q.ChoiceCount))
            .ToListAsync(cancellationToken);

    public Task<IdentityFacts?> GetIdentityFactsAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Students.AsNoTracking()
            .Where(s => s.Id == studentId)
            .Select(s => new IdentityFacts
            {
                StudentId = s.Id,
                FirstName = s.FirstName,
                LastName = s.LastName,
                PreferredName = s.PreferredName,
                HighSchool = s.HighSchool.Name,
                District = s.HighSchool.District,
                HighSchoolCity = s.HighSchool.City,
                GraduationYear = s.GraduationYear,
                MiddleSchoolName = s.MiddleSchoolName,
                AddressLine1 = s.AddressLine1,
                City = s.City,
                MobilePhone = s.MobilePhone,
                Sasid = s.Sasid,
                DateOfBirth = s.DateOfBirth,
                LinkStatus = s.LinkStatus,
                UserId = s.UserId,
            })
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<DistractorPool> GetDistractorPoolAsync(IdentityFacts facts, int max, CancellationToken cancellationToken)
    {
        // Small distinct lists of real values of the same kind; the builder drops the right answer and picks at random.
        var inDistrict = await _db.HighSchools.AsNoTracking()
            .Where(h => h.IsActive && h.District == facts.District && h.Name != facts.HighSchool)
            .Select(h => h.Name).Distinct().Take(max).ToListAsync(cancellationToken);
        var nearby = await _db.HighSchools.AsNoTracking()
            .Where(h => h.IsActive && h.City != facts.HighSchoolCity && h.Name != facts.HighSchool)
            .OrderBy(h => h.Name)
            .Select(h => h.Name).Distinct().Take(max).ToListAsync(cancellationToken);
        var middleSchools = await _db.Students.AsNoTracking()
            .Where(s => s.Id != facts.StudentId && s.MiddleSchoolName != null && s.MiddleSchoolName != facts.MiddleSchoolName)
            .Select(s => s.MiddleSchoolName!).Distinct().Take(max).ToListAsync(cancellationToken);
        var addresses = await _db.Students.AsNoTracking()
            .Where(s => s.Id != facts.StudentId && s.City == facts.City && s.AddressLine1 != facts.AddressLine1)
            .Select(s => s.AddressLine1).Distinct().Take(max).ToListAsync(cancellationToken);
        var cities = await _db.HighSchools.AsNoTracking()
            .Where(h => h.IsActive && h.City != facts.City)
            .Select(h => h.City).Distinct().Take(max).ToListAsync(cancellationToken);

        return new DistractorPool
        {
            HighSchoolsInDistrict = inDistrict,
            HighSchoolsNearby = nearby,
            MiddleSchools = middleSchools,
            AddressesInCity = addresses,
            Cities = cities,
        };
    }

    public Task<Student?> FindStudentAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Students.FirstOrDefaultAsync(s => s.Id == studentId, cancellationToken);

    public async Task<IReadOnlyList<LinkAttemptDto>> GetStudentAttemptsAsync(Guid studentId, int max, CancellationToken cancellationToken)
    {
        var accounts = _db.LinkAttempts.Where(a => a.CandidateStudentId == studentId).Select(a => a.UserId);
        return await AttemptDtosAsync(
            _db.LinkAttempts.Where(a => a.CandidateStudentId == studentId || accounts.Contains(a.UserId)), max, cancellationToken);
    }

    public async Task<IReadOnlyList<LinkAttemptDto>> GetAccountAttemptsAsync(Guid attemptId, int max, CancellationToken cancellationToken)
    {
        var account = _db.LinkAttempts.Where(a => a.Id == attemptId).Select(a => a.UserId);
        return await AttemptDtosAsync(_db.LinkAttempts.Where(a => account.Contains(a.UserId)), max, cancellationToken);
    }

    public Task<LinkSummaryView?> GetSummaryAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Students.AsNoTracking()
            .Where(s => s.Id == studentId)
            .Select(s => new LinkSummaryView(
                s.FirstName,
                s.PreferredName,
                s.DateOfBirth,
                _db.Offers.Count(o => o.StudentId == s.Id && o.Status != OfferStatus.Superseded && o.Term.IsCurrent),
                _db.Terms.Where(t => t.IsCurrent).Select(t => (DateTime?)t.ClaimDeadlineAt).FirstOrDefault()))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<Guid?> FindLatestAccountIdAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.LinkAttempts.AsNoTracking()
            .Where(a => a.CandidateStudentId == studentId && a.Result != LinkResult.Unlocked)
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.FailedSetCount)
            .Select(a => (Guid?)a.UserId)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<string?> GetAccountEmailAsync(Guid userId, CancellationToken cancellationToken) =>
        _db.AppUsers.AsNoTracking().Where(u => u.Id == userId).Select(u => u.Email).FirstOrDefaultAsync(cancellationToken);

    public void Add(LinkAttempt attempt) => _db.LinkAttempts.Add(attempt);

    public void AddNotification(Notification notification) => _db.Notifications.Add(notification);

    private static async Task<IReadOnlyList<LinkAttemptDto>> AttemptDtosAsync(IQueryable<LinkAttempt> attempts, int max, CancellationToken cancellationToken)
    {
        var rows = await attempts.AsNoTracking()
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.FailedSetCount)
            .Take(max)
            .Select(a => new
            {
                a.Id,
                a.CreatedAt,
                AccountEmail = a.User.Email,
                a.Step,
                a.EnteredFirstName,
                a.EnteredLastName,
                a.EnteredDateOfBirth,
                a.CandidateStudentId,
                CandidateFirst = a.CandidateStudent == null ? null : a.CandidateStudent.FirstName,
                CandidateLast = a.CandidateStudent == null ? null : a.CandidateStudent.LastName,
                CandidatePreferred = a.CandidateStudent == null ? null : a.CandidateStudent.PreferredName,
                CandidateSasid = a.CandidateStudent == null ? null : a.CandidateStudent.Sasid,
                a.QuestionCodesAsked,
                a.Result,
                a.FailedSetCount,
            })
            .ToListAsync(cancellationToken);

        return rows.Select(r => new LinkAttemptDto
        {
            Id = r.Id,
            OccurredAt = r.CreatedAt,
            AccountEmail = r.AccountEmail,
            Step = r.Step,
            EnteredFirstName = r.EnteredFirstName,
            EnteredLastName = r.EnteredLastName,
            EnteredDateOfBirth = r.EnteredDateOfBirth,
            Candidate = r.CandidateStudentId is { } id
                ? new StudentRef(id, $"{r.CandidatePreferred ?? r.CandidateFirst} {r.CandidateLast}", r.CandidateLast!, r.CandidateFirst!,
                    r.CandidateSasid!.Length > SasidSuffixLength ? r.CandidateSasid[^SasidSuffixLength..] : r.CandidateSasid)
                : null,
            QuestionCodesAsked = string.IsNullOrEmpty(r.QuestionCodesAsked)
                ? []
                : r.QuestionCodesAsked.Split(CodeSeparator, StringSplitOptions.RemoveEmptyEntries),
            Result = r.Result,
            FailedSetCount = r.FailedSetCount,
        }).ToList();
    }
}
