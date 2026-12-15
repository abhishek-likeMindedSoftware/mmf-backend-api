using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.DTOs.Profiles;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// The college's own questions in a claim ("Questions from Salem State"). The form is the one the claim was started with (frozen),
/// built by the same code as the console preview; the server decides what is shown and required, the page only draws it.
/// </summary>
public interface IClaimCollegeFormService
{
    /// <summary>True when the claim's frozen form has at least one question the student can see, so the wizard has the extra step.</summary>
    Task<bool> HasQuestionsAsync(Claim claim, CancellationToken cancellationToken);

    Task<ServiceResult<ProfileFormDto>> GetAsync(string claimNumber, string? lang, CancellationToken cancellationToken);

    /// <summary>Visibility, required, calculated values and errors for the answers typed so far. Saves nothing.</summary>
    Task<ServiceResult<ClaimFormEvaluationDto>> EvaluateAsync(string claimNumber, ClaimFormValuesRequest request, CancellationToken cancellationToken);

    /// <summary>Re-validates on the server and, only if every shown question passes, saves the answers and marks the step done.</summary>
    Task<ServiceResult<ClaimFormEvaluationDto>> SaveAsync(string claimNumber, ClaimFormValuesRequest request, CancellationToken cancellationToken);
}
