using MyMassFuture.Application.Models.Profiles;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.DTOs.Common;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>Profile templates, sections and questions (02-data-model.md section 12).</summary>
public interface IProfileRepository
{
    /// <summary>The whole catalog; tracked when <paramref name="forUpdate"/> so the service can change it.</summary>
    Task<ProfileCatalog> LoadCatalogAsync(bool forUpdate, CancellationToken cancellationToken);

    /// <summary>A college by id (name and code for the claim-form pages). Not tracked.</summary>
    Task<Institution?> FindInstitutionAsync(Guid institutionId, CancellationToken cancellationToken);

    /// <summary>Participating colleges, by name (just one when <paramref name="onlyInstitutionId"/> is set). Not tracked.</summary>
    Task<IReadOnlyList<Institution>> GetParticipatingInstitutionsAsync(Guid? onlyInstitutionId, CancellationToken cancellationToken);

    void AddTemplate(ProfileTemplate template);

    void AddSection(ProfileSection section);

    void AddQuestion(ProfileQuestion question);

    void RemoveTemplatePlacement(ProfileTemplateSection placement);

    void RemoveSectionPlacement(ProfileSectionQuestion placement);

    /// <summary>Audit rows about any of <paramref name="entityIds"/>, newest first.</summary>
    Task<IReadOnlyList<AuditEntryDto>> GetHistoryAsync(IReadOnlyCollection<Guid> entityIds, int max, CancellationToken cancellationToken);

    /// <summary>The student's record, profile answers (not claim answers) and repeatable entries; null when not found.</summary>
    Task<StudentFormData?> GetStudentFormDataAsync(Guid studentId, CancellationToken cancellationToken);
}
