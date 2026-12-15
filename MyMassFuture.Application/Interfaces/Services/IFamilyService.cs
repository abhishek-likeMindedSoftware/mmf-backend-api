using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Family;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>What opening a family link produced: the page's data and the ids the session is made of.</summary>
public sealed record FamilyOpenResult(FamilySessionDto Session, Guid AccessId, Guid GuardianId, Guid StudentId);

/// <summary>
/// The guardian's side (E21, E22): no account. A secure link opens a short session for one student; every request checks
/// the invitation again (not revoked, not expired). The guardian reads the plan the student shared and consents to a claim.
/// </summary>
public interface IFamilyService
{
    /// <summary>Swaps a link token for a session. Unknown, revoked and expired links all get the same answer.</summary>
    Task<ServiceResult<FamilyOpenResult>> OpenAsync(string? token, CancellationToken cancellationToken);

    Task<ServiceResult<FamilySessionDto>> MeAsync(CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<FamilyStudentDto>>> StudentsAsync(CancellationToken cancellationToken);

    Task<ServiceResult<FamilyPlanDto>> PlanAsync(Guid studentId, CancellationToken cancellationToken);

    Task<ServiceResult<FamilyConsentDto>> GetConsentAsync(string claimNumber, CancellationToken cancellationToken);

    Task<ServiceResult<FamilyConsentDto>> GrantAsync(string claimNumber, GiveConsentRequest request, string? userAgent, CancellationToken cancellationToken);

    Task<ServiceResult<FamilyConsentDto>> DeclineAsync(string claimNumber, DeclineConsentRequest request, string? userAgent, CancellationToken cancellationToken);
}
