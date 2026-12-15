using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Public;

/// <summary>A published piece of page text in one language (STUDENT_GUARDIAN_PORTAL_PLAN.md section 8 "Public and content").</summary>
public sealed record ContentBlockDto(string Key, string Language, string? Title, string BodyMarkdown, int Version);

/// <summary>The claim term the portal is open for.</summary>
public sealed record TermDto(
    string Code,
    string Name,
    DateOnly StartDate,
    DateTime ClaimWindowOpensAt,
    DateTime ClaimDeadlineAt,
    DateTime? ChangeSelectionDeadlineAt);

public sealed record LandingInstitutionDto(string Slug, string ShortName, string City, decimal Latitude, decimal Longitude, string? ImageUrl);

public sealed record LandingSegmentDto(InstitutionSegment Segment, IReadOnlyList<LandingInstitutionDto> Institutions);

/// <summary>Everything the signed-out landing page shows: the term, the common questions and the participating colleges by segment.</summary>
public sealed record LandingDto(TermDto Term, ContentBlockDto Faq, IReadOnlyList<LandingSegmentDto> Segments);

public sealed record SupportDto(string SupportPhone, string SupportEmail);
