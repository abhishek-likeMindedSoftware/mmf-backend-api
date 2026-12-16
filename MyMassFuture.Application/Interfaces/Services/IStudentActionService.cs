using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// The Student 360 header actions that reach the student rather than change the record (DHE_CONSOLE_PLAN.md section 8.3):
/// send the claim confirmation email again, and open the portal as the student, read-only. Both are audited.
/// </summary>
public interface IStudentActionService
{
    /// <summary>Program Administrator or Operations Analyst, with a reason: the claim confirmation email goes again to the claim's contact email.</summary>
    Task<ServiceResult<ConfirmationSentDto>> ResendConfirmationAsync(Guid studentId, ReasonRequest request, CancellationToken cancellationToken);

    /// <summary>Any DHE staff role: a five-minute, read-only portal token for a linked student.</summary>
    Task<ServiceResult<PreviewTokenDto>> CreatePreviewTokenAsync(Guid studentId, CancellationToken cancellationToken);
}
