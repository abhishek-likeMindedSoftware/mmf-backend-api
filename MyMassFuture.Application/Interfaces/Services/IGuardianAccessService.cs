using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Family;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>The student's side of Family Access: invite a parent or guardian by a secure link, and ask one to consent to a claim (E21, E22). The link is emailed to the guardian and never returned to the student.</summary>
public interface IGuardianAccessService
{
    Task<ServiceResult<IReadOnlyList<GuardianAccessDto>>> ListAsync(CancellationToken cancellationToken);

    Task<ServiceResult<GuardianAccessDto>> InviteAsync(InviteGuardianRequest request, CancellationToken cancellationToken);

    Task<ServiceResult<GuardianAccessDto>> UpdateAsync(Guid id, UpdateGuardianPermissionsRequest request, CancellationToken cancellationToken);

    /// <summary>A new link; the old one stops working.</summary>
    Task<ServiceResult<GuardianAccessDto>> ResendAsync(Guid id, CancellationToken cancellationToken);

    Task<ServiceResult<GuardianAccessDto>> RevokeAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Asks a guardian to consent to this claim. Asking again renews the link and the old one stops working.</summary>
    Task<ServiceResult<ConsentRequestDto>> AskConsentAsync(string claimNumber, AskConsentRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// For a student with no guardian yet: adds the guardian and asks them to consent to this claim in one step. One combined email
    /// tells them to register and then give consent. A guardian the student already invited with this email is reused.
    /// </summary>
    Task<ServiceResult<ConsentRequestDto>> InviteAndAskConsentAsync(string claimNumber, InviteAndAskConsentRequest request, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<ConsentRequestDto>>> ListConsentRequestsAsync(string claimNumber, CancellationToken cancellationToken);

    Task<ServiceResult<ConsentRequestDto>> CancelConsentRequestAsync(string claimNumber, Guid requestId, CancellationToken cancellationToken);
}
