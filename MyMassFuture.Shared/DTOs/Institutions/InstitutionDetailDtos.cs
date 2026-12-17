using MyMassFuture.Shared.DTOs.Reference;

namespace MyMassFuture.Shared.DTOs.Institutions;

/// <summary>
/// <c>GET /api/console/institutions/{id}</c>: the Institution detail header (DHE_CONSOLE_PLAN.md section 8.3 "Institution
/// detail"). The college as the Institutions reference set reads it, its delivery channel, the tab counts and the
/// current term's figures.
/// </summary>
public sealed class InstitutionDetailDto
{
    public InstitutionDto Institution { get; init; } = new();

    /// <summary>The active delivery channel, else an inactive one; null when the college has none.</summary>
    public ChannelDto? Channel { get; init; }

    public InstitutionCountsDto Counts { get; init; } = new(0, 0, 0, 0, 0);

    /// <summary>The current term's figures; null when no term is current.</summary>
    public InstitutionTermFiguresDto? CurrentTerm { get; init; }
}

/// <summary>
/// The counts on the Institution detail tabs, over every term. <c>Claims</c> counts submitted claims only (drafts are the
/// student's own), as the Claims tab lists them; <c>Users</c> counts the college's active console accounts.
/// </summary>
public sealed record InstitutionCountsDto(int Programs, int DirectAdmissionPrograms, int Offers, int Claims, int Users);

/// <summary>
/// One term's figures for a college. Offers leave out Superseded and Withdrawn; claims submitted are Submitted, Delivered
/// and Acknowledged; failed deliveries are deliveries of the term's claims in Failed.
/// </summary>
public sealed record InstitutionTermFiguresDto(
    string TermCode,
    string TermName,
    int Offers,
    int OffersClaimed,
    int ClaimsSubmitted,
    int ClaimsAcknowledged,
    int FailedDeliveries);
