using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Offers;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>The signed-in student's offers, the college explorer and the cost planner (portal "offers" area).</summary>
public interface IOfferService
{
    Task<ServiceResult<OfferListDto>> ListAsync(OfferListQuery query, CancellationToken cancellationToken);

    /// <summary>Also records one "offer viewed" event per day (not in staff preview).</summary>
    Task<ServiceResult<OfferDetailDto>> GetAsync(string slug, CancellationToken cancellationToken);

    Task<ServiceResult<SavedOfferResponse>> SetSavedAsync(string slug, bool isSaved, CancellationToken cancellationToken);

    Task<ServiceResult<NoteResponse>> SetNoteAsync(string slug, string? note, CancellationToken cancellationToken);

    /// <summary>Starts a message thread with the college about this offer.</summary>
    Task<ServiceResult<AskQuestionResponse>> AskAsync(string slug, AskQuestionRequest request, CancellationToken cancellationToken);

    Task<ServiceResult<CompareDto>> CompareAsync(string? slugs, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<InstitutionMapItemDto>>> ListInstitutionsAsync(InstitutionListQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<InstitutionProfileDto>> GetInstitutionAsync(string slug, CancellationToken cancellationToken);

    Task<ServiceResult<PlanDto>> GetPlanAsync(string slug, CancellationToken cancellationToken);

    Task<ServiceResult<PlanDto>> SavePlanAsync(string slug, PlanInputsDto inputs, CancellationToken cancellationToken);
}
