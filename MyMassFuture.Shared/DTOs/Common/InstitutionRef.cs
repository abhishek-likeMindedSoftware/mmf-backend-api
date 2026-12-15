using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Common;

/// <summary>A short reference to a college, used wherever a DTO names one (DHE_CONSOLE_PLAN.md section 8).</summary>
public sealed record InstitutionRef(string Code, string ShortName, string Slug, InstitutionSegment Segment);
