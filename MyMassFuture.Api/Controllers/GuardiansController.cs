using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Family;

namespace MyMassFuture.Api.Controllers;

/// <summary>
/// The student's Family Access (E21) and their requests for a guardian's consent to a claim (E22). Nothing is emailed:
/// an invitation or request returns its link once, for the "Copy link" button.
/// </summary>
[Authorize(Policy = PolicyConstants.LinkedStudent)]
public sealed class GuardiansController : ApiControllerBase
{
    private readonly IGuardianAccessService _guardians;

    public GuardiansController(IGuardianAccessService guardians)
    {
        _guardians = guardians;
    }

    [HttpGet("api/portal/guardians")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<GuardianAccessDto>>>> List(CancellationToken cancellationToken) =>
        FromResult(await _guardians.ListAsync(cancellationToken));

    [HttpPost("api/portal/guardians")]
    public async Task<ActionResult<ApiResponse<GuardianAccessDto>>> Invite([FromBody] InviteGuardianRequest request, CancellationToken cancellationToken) =>
        FromResult(await _guardians.InviteAsync(request, cancellationToken), System.Net.HttpStatusCode.Created);

    [HttpPut("api/portal/guardians/{id:guid}")]
    public async Task<ActionResult<ApiResponse<GuardianAccessDto>>> Update(Guid id, [FromBody] UpdateGuardianPermissionsRequest request, CancellationToken cancellationToken) =>
        FromResult(await _guardians.UpdateAsync(id, request, cancellationToken));

    [HttpPost("api/portal/guardians/{id:guid}/resend")]
    public async Task<ActionResult<ApiResponse<GuardianAccessDto>>> Resend(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _guardians.ResendAsync(id, cancellationToken));

    [HttpDelete("api/portal/guardians/{id:guid}")]
    public async Task<ActionResult<ApiResponse<GuardianAccessDto>>> Revoke(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _guardians.RevokeAsync(id, cancellationToken));

    [HttpGet("api/portal/claims/{claimNumber}/consent-requests")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ConsentRequestDto>>>> Requests(string claimNumber, CancellationToken cancellationToken) =>
        FromResult(await _guardians.ListConsentRequestsAsync(claimNumber, cancellationToken));

    [HttpPost("api/portal/claims/{claimNumber}/consent-requests")]
    public async Task<ActionResult<ApiResponse<ConsentRequestDto>>> Ask(string claimNumber, [FromBody] AskConsentRequest request, CancellationToken cancellationToken) =>
        FromResult(await _guardians.AskConsentAsync(claimNumber, request, cancellationToken));

    [HttpPost("api/portal/claims/{claimNumber}/guardian-consent")]
    public async Task<ActionResult<ApiResponse<ConsentRequestDto>>> InviteAndAsk(string claimNumber, [FromBody] InviteAndAskConsentRequest request, CancellationToken cancellationToken) =>
        FromResult(await _guardians.InviteAndAskConsentAsync(claimNumber, request, cancellationToken), System.Net.HttpStatusCode.Created);

    [HttpDelete("api/portal/claims/{claimNumber}/consent-requests/{requestId:guid}")]
    public async Task<ActionResult<ApiResponse<ConsentRequestDto>>> Cancel(string claimNumber, Guid requestId, CancellationToken cancellationToken) =>
        FromResult(await _guardians.CancelConsentRequestAsync(claimNumber, requestId, cancellationToken));
}
