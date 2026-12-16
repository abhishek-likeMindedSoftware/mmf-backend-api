using MyMassFuture.Application.Models.Reports;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>The grouped, no-tracking queries behind the standard reports. Every method aggregates in SQL; none loads entities.</summary>
public interface IReportRepository
{
    Task<ParticipationView> GetParticipationAsync(
        Guid termId, IReadOnlyCollection<OfferStatus> inactiveOffers, IReadOnlyCollection<ClaimStatus> submitted, CancellationToken cancellationToken);

    Task<IReadOnlyList<InstitutionOfferCount>> GetOffersByInstitutionAsync(Guid termId, ReportScope scope, CancellationToken cancellationToken);

    Task<ClaimsActivityView> GetClaimsActivityAsync(DateTime fromUtc, DateTime toUtc, ReportScope scope, CancellationToken cancellationToken);

    /// <summary>Claims of the term with a submitted time (in the range when given), and the Failed deliveries of those claims.</summary>
    Task<InstitutionActivityView> GetInstitutionActivityAsync(
        Guid termId, DateTime? fromUtc, DateTime? toUtc, ReportScope scope, CancellationToken cancellationToken);

    /// <summary>The term's offer files, newest version first.</summary>
    Task<IReadOnlyList<OfferFileReportRow>> GetOfferFilesAsync(Guid termId, OfferFileStatus? status, CancellationToken cancellationToken);

    /// <summary>Open work items (overdue when the due date is before <paramref name="today"/>), and those resolved since <paramref name="resolvedFromUtc"/>.</summary>
    Task<WorkItemAgingView> GetWorkItemAgingAsync(DateOnly today, DateTime resolvedFromUtc, CancellationToken cancellationToken);
}
