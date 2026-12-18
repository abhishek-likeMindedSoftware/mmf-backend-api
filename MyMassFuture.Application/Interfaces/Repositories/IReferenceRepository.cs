using MyMassFuture.Application.Models.Profiles;
using MyMassFuture.Shared.DTOs.Common;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>Read-only reference data for the console's pick lists.</summary>
public interface IReferenceRepository
{
    /// <summary>Active colleges by short name; only <paramref name="onlyInstitutionId"/> when set.</summary>
    Task<IReadOnlyList<InstitutionRef>> GetInstitutionsAsync(Guid? onlyInstitutionId, CancellationToken cancellationToken);

    Task<IReadOnlyList<TermRef>> GetTermsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Every active LookupCategory, by sort order and name, with its active LookupValue rows (a list with no values yet has
    /// none). Inactive lists are left out, so a code missing here is not a list that can be used.
    /// </summary>
    Task<IReadOnlyList<ChoiceCategoryView>> GetChoiceCategoriesAsync(CancellationToken cancellationToken);

    /// <summary>The <c>AllowedUploadTypes</c> program setting as lower-case extensions (empty when there is no settings row).</summary>
    Task<IReadOnlyList<string>> GetAllowedUploadTypesAsync(CancellationToken cancellationToken);

    Task<Guid?> FindTermIdAsync(string code, CancellationToken cancellationToken);

    /// <summary>The term marked current, or null when none is.</summary>
    Task<Guid?> FindCurrentTermIdAsync(CancellationToken cancellationToken);

    Task<Guid?> FindInstitutionIdAsync(string code, CancellationToken cancellationToken);

    /// <summary>The id and name of the active high school with this DESE code; null when there is none.</summary>
    Task<HighSchoolRef?> FindActiveHighSchoolAsync(string deseOrgCode, CancellationToken cancellationToken);

    /// <summary>Up to <paramref name="max"/> active students whose name contains, or whose SASID ends with, the query.</summary>
    Task<IReadOnlyList<StudentRef>> SearchStudentsAsync(string query, int max, CancellationToken cancellationToken);
}
