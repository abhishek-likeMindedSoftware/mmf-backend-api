using System.ComponentModel.DataAnnotations;
using MyMassFuture.Shared.DTOs.Auth;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Reference;

// Reference data in the console (DHE_CONSOLE_PLAN.md section 8.3 "Settings and reference data"). Each DTO is both the grid
// row and, inside SaveReferenceRequest<T>, the body of a save: the id in a body is ignored. Shape checks are here; codes,
// links and "in use" are checked by ReferenceDataService. Codes (and the parent of a program or lookup value) are fixed
// once created, because offer files, answers and other records refer to them.

/// <summary><c>POST</c> and <c>PUT /api/console/reference/{set}</c>: the item and the reason the audit log keeps.</summary>
public sealed class SaveReferenceRequest<T>
    where T : class
{
    [Required]
    public T Item { get; set; } = null!;

    [Required]
    public string Reason { get; set; } = string.Empty;
}

/// <summary>A pattern for codes: letters, digits, underscores and hyphens.</summary>
public static class ReferenceFieldRules
{
    public const string CodePattern = "^[A-Za-z0-9][A-Za-z0-9_-]*$";
    public const string CodeMessage = "Use letters, numbers, underscores or hyphens, starting with a letter or number.";
    public const string SlugPattern = "^[a-z0-9]+(-[a-z0-9]+)*$";
    public const string SlugMessage = "Use lowercase letters and numbers separated by single hyphens.";
    public const string SecretNamePattern = "^[A-Za-z0-9-]+$";
    public const string SecretNameMessage = "Enter the key vault secret name (letters, numbers and hyphens), never the secret itself.";
    public const string LookupCategoryCodePattern = "^[A-Z][A-Za-z0-9]*$";
    public const string LookupCategoryCodeMessage = "Use letters and numbers with no spaces, starting with a capital letter, such as SupportNeeds.";
    public const string StatePattern = "^[A-Z]{2}$";
    public const string StateMessage = "Choose the state.";
    public const string PostalCodePattern = "^[0-9]{5}(-[0-9]{4})?$";
    public const string PostalCodeMessage = "Enter a 5-digit ZIP code, such as 01970, or ZIP+4.";
    public const int AddressLineMax = 120;
    /// <summary>Latitude and longitude are stored as decimal(9,6).</summary>
    public const int CoordinateDecimals = 6;
    public const string CoordinateMessage = "Use up to 6 digits after the decimal point.";
}

public sealed class InstitutionDto
{
    public Guid Id { get; set; }

    [Required, MaxLength(20), RegularExpression(ReferenceFieldRules.CodePattern, ErrorMessage = ReferenceFieldRules.CodeMessage)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(60)]
    public string ShortName { get; set; } = string.Empty;

    [Required, MaxLength(80), RegularExpression(ReferenceFieldRules.SlugPattern, ErrorMessage = ReferenceFieldRules.SlugMessage)]
    public string Slug { get; set; } = string.Empty;

    public InstitutionSegment Segment { get; set; }
    public Region Region { get; set; }

    /// <summary>Required on save; null only on colleges saved before addresses were kept.</summary>
    [Required, MaxLength(ReferenceFieldRules.AddressLineMax)]
    public string? AddressLine1 { get; set; }

    [MaxLength(ReferenceFieldRules.AddressLineMax)]
    public string? AddressLine2 { get; set; }

    [Required, MaxLength(80)]
    public string City { get; set; } = string.Empty;

    [Required, RegularExpression(ReferenceFieldRules.StatePattern, ErrorMessage = ReferenceFieldRules.StateMessage)]
    public string? State { get; set; }

    [Required, MaxLength(10), RegularExpression(ReferenceFieldRules.PostalCodePattern, ErrorMessage = ReferenceFieldRules.PostalCodeMessage)]
    public string? PostalCode { get; set; }

    [Range(-90, 90)]
    public decimal Latitude { get; set; }

    [Range(-180, 180)]
    public decimal Longitude { get; set; }

    public bool HousingAvailable { get; set; }

    /// <summary>Students claiming a spot may choose more than one program. False (one program) by default.</summary>
    public bool AllowMultiplePrograms { get; set; }

    public bool IsParticipating { get; set; }
    public bool IsActive { get; set; } = true;

    [MaxLength(250), Url]
    public string? WebsiteUrl { get; set; }

    [MaxLength(150), EmailAddress]
    public string? AdmissionsEmail { get; set; }

    [MaxLength(20), RegularExpression(AuthFieldLimits.PhonePattern, ErrorMessage = AuthFieldLimits.PhoneMessage)]
    public string? AdmissionsPhone { get; set; }

    [MaxLength(4000)]
    public string? Overview { get; set; }

    [MaxLength(4000)]
    public string? Highlights { get; set; }

    [Range(0, 1_000_000)]
    public int? UndergraduateEnrollment { get; set; }
}

public sealed class ProgramRefDto
{
    public Guid Id { get; set; }

    [Required, MaxLength(20)]
    public string InstitutionCode { get; set; } = string.Empty;

    [Required, MaxLength(30), RegularExpression(ReferenceFieldRules.CodePattern, ErrorMessage = ReferenceFieldRules.CodeMessage)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    public Credential Credential { get; set; }

    [Required, MaxLength(30)]
    public string InterestAreaCode { get; set; } = string.Empty;

    public bool DirectAdmissionEligible { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class TermDetailDto
{
    public Guid Id { get; set; }

    [Required, MaxLength(10), RegularExpression(ReferenceFieldRules.CodePattern, ErrorMessage = ReferenceFieldRules.CodeMessage)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(40)]
    public string Name { get; set; } = string.Empty;

    public DateOnly StartDate { get; set; }
    public DateTime ClaimWindowOpensAt { get; set; }
    public DateTime ClaimDeadlineAt { get; set; }
    public DateTime? ChangeSelectionDeadlineAt { get; set; }

    /// <summary>Making a term current makes the previous one not current, in the same save.</summary>
    public bool IsCurrent { get; set; }
}

public sealed class HighSchoolDto
{
    public Guid Id { get; set; }

    [Required, MaxLength(10), RegularExpression(ReferenceFieldRules.CodePattern, ErrorMessage = ReferenceFieldRules.CodeMessage)]
    public string DeseOrgCode { get; set; } = string.Empty;

    [Required, MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(150)]
    public string District { get; set; } = string.Empty;

    [Required, MaxLength(80)]
    public string City { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
}

public sealed class InterestAreaDto
{
    public Guid Id { get; set; }

    [Required, MaxLength(30), RegularExpression(ReferenceFieldRules.CodePattern, ErrorMessage = ReferenceFieldRules.CodeMessage)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(80)]
    public string Name { get; set; } = string.Empty;

    [Range(0, 10_000)]
    public int SortOrder { get; set; }
}

public sealed class LookupValueDto
{
    public Guid Id { get; set; }

    /// <summary>The id of an active <see cref="LookupCategoryDto"/>: the list the value belongs to. Fixed once created.</summary>
    [Required]
    public Guid LookupCategoryId { get; set; }

    /// <summary>The list's code (<c>SupportNeeds</c>); read only, ignored on save.</summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>The list's name ("Support needs"); read only, ignored on save.</summary>
    public string CategoryName { get; set; } = string.Empty;

    [Required, MaxLength(40), RegularExpression(ReferenceFieldRules.CodePattern, ErrorMessage = ReferenceFieldRules.CodeMessage)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(100)]
    public string Label { get; set; } = string.Empty;

    [Range(0, 10_000)]
    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;
}

/// <summary>
/// A lookup list (LookupCategory): the lists lookup values and profile choice questions use. The code is fixed once
/// created; a system list or a list active questions use stays active.
/// </summary>
public sealed class LookupCategoryDto
{
    public Guid Id { get; set; }

    [Required, MaxLength(40), RegularExpression(ReferenceFieldRules.LookupCategoryCodePattern, ErrorMessage = ReferenceFieldRules.LookupCategoryCodeMessage)]
    public string Code { get; set; } = string.Empty;

    /// <summary>Plural, sentence case ("Support needs").</summary>
    [Required, MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(300)]
    public string? Description { get; set; }

    /// <summary>The program depends on this list; read only, ignored on save (lists added in the console are never system lists).</summary>
    public bool IsSystem { get; set; }

    [Range(0, 10_000)]
    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Active values in the list; read only.</summary>
    public int ValueCount { get; set; }

    /// <summary>Active profile questions that take their choices from the list; read only.</summary>
    public int QuestionCount { get; set; }
}

public sealed class ChannelDto
{
    public Guid Id { get; set; }

    [Required, MaxLength(20)]
    public string InstitutionCode { get; set; } = string.Empty;

    public ChannelType ChannelType { get; set; }

    /// <summary>An absolute URL (https for RestApi and Crm, sftp for Sftp). None for Portal: it is not kept.</summary>
    [MaxLength(250)]
    public string? EndpointUrl { get; set; }

    /// <summary>A key vault secret name only, never a secret.</summary>
    [MaxLength(100), RegularExpression(ReferenceFieldRules.SecretNamePattern, ErrorMessage = ReferenceFieldRules.SecretNameMessage)]
    public string? SecretName { get; set; }

    [Required, MaxLength(10)]
    public string PayloadVersion { get; set; } = "1.0";

    public bool IsActive { get; set; } = true;
}
