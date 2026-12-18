using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.Profiles;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.DTOs.Common;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IProfileRepository"/>
public sealed class ProfileRepository : IProfileRepository
{
    private readonly MyMassFutureDbContext _db;

    public ProfileRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public Task<Institution?> FindInstitutionAsync(Guid institutionId, CancellationToken cancellationToken) =>
        _db.Institutions.AsNoTracking().FirstOrDefaultAsync(i => i.Id == institutionId, cancellationToken);

    public async Task<IReadOnlyList<Institution>> GetParticipatingInstitutionsAsync(Guid? onlyInstitutionId, CancellationToken cancellationToken) =>
        await _db.Institutions.AsNoTracking()
            .Where(i => i.IsActive && i.IsParticipating && (onlyInstitutionId == null || i.Id == onlyInstitutionId))
            .OrderBy(i => i.Name)
            .ToListAsync(cancellationToken);

    public async Task<ProfileCatalog> LoadCatalogAsync(bool forUpdate, CancellationToken cancellationToken)
    {
        IQueryable<T> Source<T>(DbSet<T> set) where T : class => forUpdate ? set : set.AsNoTracking();

        var templates = await Source(_db.ProfileTemplates)
            .Include(t => t.Sections)
            .Include(t => t.Term)
            .Include(t => t.Institution)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        var sections = await Source(_db.ProfileSections).Include(s => s.Questions).ToListAsync(cancellationToken);
        var questions = await Source(_db.ProfileQuestions).Include(q => q.BoundFieldPolicy).ToListAsync(cancellationToken);

        var answerCounts = await _db.ProfileAnswers.AsNoTracking()
            .GroupBy(a => a.QuestionId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);
        var submissionCounts = await _db.ProfileSubmissions.AsNoTracking()
            .GroupBy(s => s.TemplateId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        return new ProfileCatalog
        {
            Templates = templates,
            Sections = sections,
            Questions = questions,
            AnswerCounts = answerCounts,
            SubmissionCounts = submissionCounts,
        };
    }

    public void AddTemplate(ProfileTemplate template) => _db.ProfileTemplates.Add(template);

    public void AddSection(ProfileSection section) => _db.ProfileSections.Add(section);

    public void AddQuestion(ProfileQuestion question) => _db.ProfileQuestions.Add(question);

    public void RemoveTemplatePlacement(ProfileTemplateSection placement) => _db.ProfileTemplateSections.Remove(placement);

    public void RemoveSectionPlacement(ProfileSectionQuestion placement) => _db.ProfileSectionQuestions.Remove(placement);

    public async Task<IReadOnlyList<AuditEntryDto>> GetHistoryAsync(IReadOnlyCollection<Guid> entityIds, int max, CancellationToken cancellationToken) =>
        await _db.AuditLogs.AsNoTracking()
            .Where(a => entityIds.Contains(a.EntityId))
            .OrderByDescending(a => a.OccurredAt)
            .ThenByDescending(a => a.Id)
            .Take(max)
            .Select(a => new AuditEntryDto(
                a.Id, a.OccurredAt, a.ActorType, a.ActorId, a.Action, a.EntityName, a.EntityId,
                a.FieldName, a.OldValue, a.NewValue, a.Reason, a.CorrelationId))
            .ToListAsync(cancellationToken);

    public async Task<StudentFormData?> GetStudentFormDataAsync(Guid studentId, CancellationToken cancellationToken)
    {
        var record = await _db.Students.AsNoTracking()
            .Where(s => s.Id == studentId && s.IsActive)
            .Select(s => new { Student = s, HighSchoolName = s.HighSchool.Name, HighSchoolCode = s.HighSchool.DeseOrgCode })
            .FirstOrDefaultAsync(cancellationToken);
        if (record is null)
        {
            return null;
        }

        var answers = await _db.ProfileAnswers.AsNoTracking()
            .Where(a => a.StudentId == studentId && a.ClaimId == null)
            .ToListAsync(cancellationToken);
        var entries = await _db.ProfileSectionEntries.AsNoTracking()
            .Where(e => e.StudentId == studentId && e.ClaimId == null)
            .OrderBy(e => e.SortOrder)
            .ToListAsync(cancellationToken);

        return new StudentFormData
        {
            Student = record.Student, HighSchoolName = record.HighSchoolName, HighSchoolCode = record.HighSchoolCode, Answers = answers, Entries = entries,
        };
    }
}
