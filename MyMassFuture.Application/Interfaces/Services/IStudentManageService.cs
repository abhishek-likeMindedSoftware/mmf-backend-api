using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Add and delete a student record in the console. Program Administrators only; DHE staff who cannot do this get 403 and everyone
/// else 404. Both are audited with a reason.
/// </summary>
public interface IStudentManageService
{
    /// <summary>
    /// Adds a student, as a new SASID in the DESE file would. The SASID, the email address and the high school are checked; the
    /// student links to the record later through an invitation.
    /// </summary>
    Task<ServiceResult<Student360Dto>> CreateAsync(CreateStudentRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a student and their offers (a soft delete: the audit log keeps them). A record linked to an account (unlink it first)
    /// or with a claim that is not withdrawn (withdraw the claim first) is refused.
    /// </summary>
    Task<ServiceResult> DeleteAsync(Guid studentId, ReasonRequest request, CancellationToken cancellationToken);
}
