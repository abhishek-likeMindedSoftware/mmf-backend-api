using MyMassFuture.Application.Models.Students;
using MyMassFuture.Core.Entities;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>Profile correction requests for the console (DHE_CONSOLE_PLAN.md section 8.3, Profile corrections).</summary>
public interface ICorrectionRepository
{
    /// <summary>The Profile corrections grid source (no tracking): every request with its student, document and work item.</summary>
    IQueryable<CorrectionGridSource> GridRows();

    /// <summary>The request, tracked, with its student (and the student's high school) and its work item; null when unknown.</summary>
    Task<ProfileChangeRequest?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The id of the active high school whose name or DESE code is <paramref name="nameOrCode"/> (any letter case), or null.</summary>
    Task<Guid?> FindActiveHighSchoolIdAsync(string nameOrCode, CancellationToken cancellationToken);
}
