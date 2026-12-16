using MyMassFuture.Application.Models.Overview;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>Read-only counts for the console Overview (DHE_CONSOLE_PLAN.md section 11). Grouped counts only; no rows are loaded.</summary>
public interface IOverviewRepository
{
    /// <summary>The term with this code, or the current term when <paramref name="code"/> is empty; null when there is none.</summary>
    Task<OverviewTermView?> FindTermAsync(string? code, CancellationToken cancellationToken);

    /// <summary>
    /// The term's figures. <paramref name="institutionId"/> limits every count to one college (institution users).
    /// An offer counts when its status is not one of <paramref name="inactiveOfferStatuses"/>; a claim counts as submitted when its
    /// status is one of <paramref name="submittedClaimStatuses"/>. Submissions are grouped by UTC hour from <paramref name="submittedFromUtc"/>.
    /// </summary>
    Task<OverviewFiguresView> GetFiguresAsync(
        Guid termId,
        Guid? institutionId,
        IReadOnlyCollection<OfferStatus> inactiveOfferStatuses,
        IReadOnlyCollection<ClaimStatus> submittedClaimStatuses,
        DateTime submittedFromUtc,
        CancellationToken cancellationToken);

    /// <summary>The college's deliveries in Delivered (not yet acknowledged) and its document requests in Uploaded.</summary>
    Task<OverviewInstitutionActionsView> GetInstitutionActionsAsync(Guid institutionId, CancellationToken cancellationToken);
}
