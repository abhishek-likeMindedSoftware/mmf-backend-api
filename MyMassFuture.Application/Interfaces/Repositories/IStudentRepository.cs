using MyMassFuture.Application.Models.Students;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>Student reads for the console.</summary>
public interface IStudentRepository
{
    /// <summary>
    /// The Students grid source: a no-tracking projection of every student, with the latest claim that is not
    /// withdrawn, the offer count and the last activity as correlated subqueries. The grid engine composes on it.
    /// </summary>
    IQueryable<StudentGridSource> GridRows();
}
