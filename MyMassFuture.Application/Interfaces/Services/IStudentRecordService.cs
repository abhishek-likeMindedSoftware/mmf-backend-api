using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Student 360 in the console (DHE_CONSOLE_PLAN.md section 8.3 "Students and Student 360") and the staff linking actions of
/// 03-business-rules.md section 1.4. DHE staff only; changes need a reason and are audited.
/// </summary>
public interface IStudentRecordService
{
    Task<ServiceResult<Student360Dto>> GetAsync(Guid studentId, CancellationToken cancellationToken);

    Task<ServiceResult<StudentLinkingTabDto>> GetLinkingAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>Locked → NotLinked and the failed sets reset; the student is notified.</summary>
    Task<ServiceResult<Student360Dto>> UnlockAsync(Guid studentId, ReasonRequest request, CancellationToken cancellationToken);

    /// <summary>Links the account of a link attempt to the student (LinkedByDhe); the student is notified.</summary>
    Task<ServiceResult<Student360Dto>> LinkAsync(Guid studentId, LinkStudentRequest request, CancellationToken cancellationToken);

    /// <summary>Program Administrator only: clears the link and signs that account out everywhere; claims are untouched.</summary>
    Task<ServiceResult<Student360Dto>> UnlinkAsync(Guid studentId, ReasonRequest request, CancellationToken cancellationToken);
}
