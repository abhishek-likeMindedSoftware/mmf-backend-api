using MyMassFuture.Application.Models.Auth;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Auth;
using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Staff "Impersonate" (MASTER_PLAN.md section 5.2): a Program Administrator or Operations Analyst opens the portal
/// signed in as a linked student. The console asks for a single-use handoff code; the portal trades it for a student
/// session that names the staff user as the actor and ends after <c>Jwt:ImpersonationMinutes</c>. Both steps are audited.
/// </summary>
public interface IImpersonationService
{
    /// <summary>
    /// Console: the portal address to open, with a handoff code valid for <c>Jwt:ImpersonationHandoffSeconds</c>.
    /// 404 for a record that does not exist or a caller who is not DHE staff, 403 for a read-only staff role, 409
    /// LINK_STUDENT_NOT_LINKED or IMPERSONATION_UNAVAILABLE.
    /// </summary>
    Task<ServiceResult<ImpersonationStartDto>> StartAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>
    /// Portal: trades the handoff code for an impersonation session. The code is spent on the first try, valid or
    /// not. 400 AUTH_TOKEN_INVALID when the code is unknown, used or expired, or when the staff user or the student's
    /// account no longer qualifies.
    /// </summary>
    Task<ServiceResult<AuthSession<MeDto>>> RedeemAsync(ImpersonationRedeemRequest request, CancellationToken cancellationToken);
}
