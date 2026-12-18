using MyMassFuture.Application.Models.Auth;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Auth;
using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>Importing student contacts, emailing link invitations (staff) and accepting one (the student, not signed in).</summary>
public interface IInvitationService
{
    Task<ServiceResult<ImportContactsResultDto>> ImportContactsAsync(string fileName, long length, Stream content, CancellationToken cancellationToken);

    Task<ServiceResult<SendInvitationsResultDto>> SendAsync(SendInvitationsRequest request, CancellationToken cancellationToken);

    Task<ServiceResult<InvitationPreviewDto>> PreviewAsync(InvitationTokenRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Creates the student's account and signs them in, without linking the record: the portal then sends them to Find your
    /// record and the identity questions. Errors: AUTH_TOKEN_INVALID, LINK_NO_CANDIDATE, AUTH_EMAIL_TAKEN, AUTH_WEAK_PASSWORD.
    /// </summary>
    Task<ServiceResult<AuthSession<MeDto>>> AcceptAsync(AcceptInvitationRequest request, CancellationToken cancellationToken);
}
