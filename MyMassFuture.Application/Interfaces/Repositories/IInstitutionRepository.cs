using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Institutions;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>Institution detail reads for the console. The college itself and its channel come from the Reference Data sets.</summary>
public interface IInstitutionRepository
{
    /// <summary>The college's code, or null when it is unknown (or soft deleted).</summary>
    Task<string?> FindCodeAsync(Guid institutionId, CancellationToken cancellationToken);

    /// <summary>The tab counts over every term, in one query.</summary>
    Task<InstitutionCountsDto> GetCountsAsync(Guid institutionId, CancellationToken cancellationToken);

    /// <summary>One term's figures for the college, in one query; null when the term is unknown.</summary>
    Task<InstitutionTermFiguresDto?> GetTermFiguresAsync(Guid institutionId, Guid termId, CancellationToken cancellationToken);

    /// <summary>One page of the audit entries of the college, its programs and its delivery channels, newest first (pages start at 1).</summary>
    Task<Paged<AuditEntryDto>> GetHistoryAsync(Guid institutionId, int page, int pageSize, CancellationToken cancellationToken);
}
