using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Claims;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// A student's claim of one offer: start, save each step, review and discard a draft. The server is the only rule engine:
/// every rule (who can claim, when the window is open, what makes a step valid, what blocks submit) is decided here. A student
/// only ever reaches their own claim (another student's number is a 404).
/// </summary>
public interface IClaimService
{
    /// <summary>The student's Draft or active claim, or null when they have none.</summary>
    Task<ServiceResult<ClaimDto?>> GetCurrentAsync(CancellationToken cancellationToken);

    Task<ServiceResult<ClaimDto>> GetAsync(string claimNumber, CancellationToken cancellationToken);

    /// <summary>Starts a draft for an offer, or returns the draft already open for it. Another open draft needs <c>DiscardDraft</c>.</summary>
    Task<ServiceResult<ClaimDto>> StartAsync(StartClaimRequest request, CancellationToken cancellationToken);

    Task<ServiceResult<ClaimDto>> SaveProfileStepAsync(string claimNumber, SaveStep1Request request, CancellationToken cancellationToken);

    Task<ServiceResult<ClaimDto>> SaveProgramStepAsync(string claimNumber, SaveStep2Request request, CancellationToken cancellationToken);

    Task<ServiceResult<ClaimDto>> SaveHousingStepAsync(string claimNumber, SaveStep3Request request, CancellationToken cancellationToken);

    Task<ServiceResult<ClaimDto>> SaveContactStepAsync(string claimNumber, SaveStep4Request request, CancellationToken cancellationToken);

    Task<ServiceResult<ClaimDto>> SaveAgreementsStepAsync(string claimNumber, SaveStep5Request request, CancellationToken cancellationToken);

    /// <summary>Every step with whether it is valid, and everything that would block submit right now.</summary>
    Task<ServiceResult<ClaimReviewDto>> ReviewAsync(string claimNumber, CancellationToken cancellationToken);

    /// <summary>Deletes a draft. A submitted claim cannot be discarded (it can be withdrawn).</summary>
    Task<ServiceResult> DiscardAsync(string claimNumber, CancellationToken cancellationToken);

    /// <summary>
    /// Re-checks every rule and, if nothing blocks, submits: the claim is final (no step can change), the offer is Claimed and Activity records it.
    /// When something blocks, the error lists every blocker, not just the first.
    /// </summary>
    Task<ServiceResult<ClaimDto>> SubmitAsync(string claimNumber, CancellationToken cancellationToken);

    Task<ServiceResult<ConfirmationDto>> GetConfirmationAsync(string claimNumber, CancellationToken cancellationToken);

    /// <summary>The confirmation email as it would be sent. Nothing is sent.</summary>
    Task<ServiceResult<EmailPreviewDto>> GetEmailAsync(string claimNumber, CancellationToken cancellationToken);

    Task<ServiceResult<ClaimFileDto>> GetReceiptAsync(string claimNumber, CancellationToken cancellationToken);

    /// <summary>Withdraws a submitted claim (a reason is required) until the change-selection deadline. The offer opens up again.</summary>
    Task<ServiceResult<ClaimDto>> WithdrawAsync(string claimNumber, WithdrawRequest request, CancellationToken cancellationToken);

    /// <summary>Withdraws the claim and starts a draft at another college in one step.</summary>
    Task<ServiceResult<ClaimDto>> ChangeSelectionAsync(string claimNumber, ChangeSelectionRequest request, CancellationToken cancellationToken);
}
