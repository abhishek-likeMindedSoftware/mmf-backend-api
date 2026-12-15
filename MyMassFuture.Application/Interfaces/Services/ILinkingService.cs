using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Linking;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Portal record linking (03-business-rules.md sections 1.2 and 1.3, STUDENT_GUARDIAN_PORTAL_PLAN.md section 8 "Linking"):
/// the signed-in student account finds its DESE record and answers identity questions. Answers are never stored or logged.
/// </summary>
public interface ILinkingService
{
    Task<ServiceResult<FindRecordResponse>> FindRecordAsync(FindRecordRequest request, CancellationToken cancellationToken);

    /// <summary>Draws a question set for the record the account last matched.</summary>
    Task<ServiceResult<IdentityQuestionSetDto>> GetQuestionsAsync(CancellationToken cancellationToken);

    /// <summary>Checks the answers to the set. On Passed the portal refreshes its session to get a token with <c>student_id</c>.</summary>
    Task<ServiceResult<VerifyIdentityResponse>> VerifyAsync(VerifyIdentityRequest request, CancellationToken cancellationToken);

    /// <summary>The linked student's Record linked figures.</summary>
    Task<ServiceResult<LinkSummaryDto>> GetSummaryAsync(CancellationToken cancellationToken);
}
