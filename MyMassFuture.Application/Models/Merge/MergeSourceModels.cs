using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Models.Merge;

/// <summary>
/// One student's data that fills merge fields: the <c>{{fields}}</c> of a content preview and the <c>[placeholders]</c> of a
/// document template preview (Maya Santos in Development and Demo). Read in one place, <c>IMergeSourceRepository</c>.
/// </summary>
public sealed record MergeSource(
    string FirstName,
    string? MiddleName,
    string LastName,
    string? Suffix,
    string? PreferredName,
    string Sasid,
    MergeAddress Address,
    MergeOffer? Offer,
    MergeClaim? Claim);

/// <summary>The student's mailing address from the record, for the address block at the top of a letter.</summary>
public sealed record MergeAddress(string Line1, string? Line2, string City, string State, string PostalCode);

/// <summary>The offer a preview uses: the offer of the latest claim, otherwise the student's first live offer by college name.</summary>
public sealed record MergeOffer(
    string Institution,
    string? Program,
    string Term,
    DateTime ClaimDeadlineAt,
    OfferType OfferType,
    string? AdditionalStepNote,
    MergeCost? Cost,
    IReadOnlyList<MergeAid> Aid);

/// <summary>Whole dollars, as stored on <c>OfferCost</c>.</summary>
public sealed record MergeCost(
    int Tuition,
    int MandatoryFees,
    int? Housing,
    int? Meals,
    int BooksAndSupplies,
    int Transportation,
    int Personal,
    int TotalCost,
    int TotalGrants,
    int EstimatedNetCost,
    bool IsSampleFigure);

public sealed record MergeAid(string Name, int Amount);

/// <summary>
/// The student's latest claim; <see cref="IsActive"/> is false once it is withdrawn or replaced. Acknowledgments and consents
/// are their text with the version accepted.
/// </summary>
public sealed record MergeClaim(
    string ClaimNumber,
    bool IsActive,
    string Institution,
    string? Program,
    string Term,
    HousingInterest? HousingInterest,
    DateTime? SubmittedAt,
    DateTime? WithdrawnAt,
    string? WithdrawReason,
    IReadOnlyList<MergeAcceptance> Acknowledgments,
    IReadOnlyList<MergeAcceptance> Consents);

public sealed record MergeAcceptance(string Text, int Version);
