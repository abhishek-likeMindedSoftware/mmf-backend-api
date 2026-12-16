using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Models.Merge;

/// <summary>What a student's letters can be about, and the language they read.</summary>
public sealed record LetterSubjects(string Language, IReadOnlyList<LetterClaim> Claims, IReadOnlyList<LetterOffer> Offers);

public sealed record LetterClaim(Guid Id, string ClaimNumber, string Institution, ClaimStatus Status);

public sealed record LetterOffer(Guid Id, string Institution, string? Program);
