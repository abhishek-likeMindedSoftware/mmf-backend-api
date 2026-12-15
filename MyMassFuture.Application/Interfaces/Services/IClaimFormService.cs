using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.ClaimForms;
using MyMassFuture.Shared.DTOs.Common;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// The claim questions each college asks (decisions D-02 and D-07). One global form is used by every college. The first edit by a
/// college user or DHE copies it for that college; from then on the college has its own form, until "Reset to DHE standard".
/// Every change is audited. An Institution User only reaches their own college (another college is a 404).
/// </summary>
public interface IClaimFormService
{
    /// <summary>The colleges the caller may open: all participating colleges for DHE staff, only their own college for an Institution User.</summary>
    Task<ServiceResult<IReadOnlyList<ClaimFormSummaryDto>>> ListAsync(CancellationToken cancellationToken);

    Task<ServiceResult<ClaimFormDto>> GetAsync(Guid institutionId, CancellationToken cancellationToken);

    /// <summary>Copy on first edit: opens a draft for the college (a copy of the form it uses now). Does nothing if a draft is open.</summary>
    Task<ServiceResult<ClaimFormDto>> CustomizeAsync(Guid institutionId, CancellationToken cancellationToken);

    Task<ServiceResult<ClaimFormDto>> AddQuestionAsync(Guid institutionId, SaveClaimQuestionRequest request, CancellationToken cancellationToken);

    Task<ServiceResult<ClaimFormDto>> UpdateQuestionAsync(Guid institutionId, Guid questionId, SaveClaimQuestionRequest request, CancellationToken cancellationToken);

    /// <summary>Hides the question from the college's form (it stays in the history).</summary>
    Task<ServiceResult<ClaimFormDto>> RemoveQuestionAsync(Guid institutionId, Guid questionId, ClaimFormNoteRequest request, CancellationToken cancellationToken);

    /// <summary>The draft becomes the college's published form (the next version). Needs a reason.</summary>
    Task<ServiceResult<ClaimFormDto>> PublishAsync(Guid institutionId, ReasonRequest request, int? baseVersion, CancellationToken cancellationToken);

    Task<ServiceResult<ClaimFormDto>> DiscardDraftAsync(Guid institutionId, CancellationToken cancellationToken);

    /// <summary>"Reset to DHE standard": retires the college's own form and any draft. Needs a reason.</summary>
    Task<ServiceResult<ClaimFormDto>> ResetToStandardAsync(Guid institutionId, ReasonRequest request, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<AuditEntryDto>>> GetHistoryAsync(Guid institutionId, CancellationToken cancellationToken);

    /// <summary>The published template a new claim at this college uses: its own, else the global one. Null if neither exists.</summary>
    Task<ClaimFormChoice?> ResolveAsync(Guid institutionId, CancellationToken cancellationToken);
}

/// <summary>Which template a claim at a college is built from.</summary>
public sealed record ClaimFormChoice(Guid TemplateId, int Version, bool IsStandard);
