using System.ComponentModel.DataAnnotations;
using MyMassFuture.Shared.DTOs.Auth;
using MyMassFuture.Shared.DTOs.Reference;

namespace MyMassFuture.Shared.DTOs.Students;

/// <summary>The limits of the Add student fields. They match the student import and the columns of <c>Student</c>.</summary>
public static class StudentManageLimits
{
    public const int SasidLength = 10;
    public const int Name = 60;
    public const int Suffix = 10;
    public const int City = 80;
    public const int FirstGraduationYear = 2000;
    public const int LastGraduationYear = 2100;
    public const int FirstBirthYear = 1980;
    public const int MiddleSchool = 150;

    /// <summary>The codes of the Language list a student record may use.</summary>
    public static readonly IReadOnlyList<string> Languages = ["en", "es", "zh", "ar", "ru"];
}

/// <summary>
/// <c>POST /api/console/students</c> (Program Administrator): a new student record, as the DESE file would hold it. The student
/// links to it later through an invitation. The reason is kept in the audit log.
/// </summary>
public sealed class CreateStudentRequest
{
    [Required, StringLength(StudentManageLimits.SasidLength, MinimumLength = StudentManageLimits.SasidLength)]
    [RegularExpression("^[0-9]+$", ErrorMessage = "The SASID is 10 digits.")]
    public string Sasid { get; set; } = string.Empty;

    [Required, MaxLength(StudentManageLimits.Name)]
    public string FirstName { get; set; } = string.Empty;

    [MaxLength(StudentManageLimits.Name)]
    public string? MiddleName { get; set; }

    [Required, MaxLength(StudentManageLimits.Name)]
    public string LastName { get; set; } = string.Empty;

    [MaxLength(StudentManageLimits.Suffix)]
    public string? Suffix { get; set; }

    [MaxLength(StudentContactLimits.PreferredName)]
    public string? PreferredName { get; set; }

    [Required]
    public DateOnly? DateOfBirth { get; set; }

    /// <summary>The DESE organization code of an active high school.</summary>
    [Required, MaxLength(10)]
    public string HighSchoolCode { get; set; } = string.Empty;

    [Required, Range(StudentManageLimits.FirstGraduationYear, StudentManageLimits.LastGraduationYear)]
    public int? GraduationYear { get; set; }

    [Required, MaxLength(ReferenceFieldRules.AddressLineMax)]
    public string AddressLine1 { get; set; } = string.Empty;

    [MaxLength(ReferenceFieldRules.AddressLineMax)]
    public string? AddressLine2 { get; set; }

    [Required, MaxLength(StudentManageLimits.City)]
    public string City { get; set; } = string.Empty;

    [Required, RegularExpression(ReferenceFieldRules.StatePattern, ErrorMessage = ReferenceFieldRules.StateMessage)]
    public string State { get; set; } = string.Empty;

    [Required, RegularExpression(ReferenceFieldRules.PostalCodePattern, ErrorMessage = ReferenceFieldRules.PostalCodeMessage)]
    public string PostalCode { get; set; } = string.Empty;

    [EmailAddress, MaxLength(AuthFieldLimits.Email)]
    public string? Email { get; set; }

    [MaxLength(AuthFieldLimits.Phone)]
    [RegularExpression(AuthFieldLimits.PhonePattern, ErrorMessage = AuthFieldLimits.PhoneMessage)]
    public string? MobilePhone { get; set; }

    /// <summary>A code of the Language list: en, es, zh, ar or ru. Empty means en.</summary>
    [MaxLength(StudentContactLimits.Language)]
    public string? PreferredLanguage { get; set; }

    [Required]
    public string Reason { get; set; } = string.Empty;
}

/// <summary>
/// <c>PUT /api/console/students/{id}/record</c> (Program Administrator or Operations Analyst): replaces the school record
/// fields of Student 360 Edit record, with the same rules as Add student. The SASID is not changed here. An empty middle
/// name, suffix, address line 2 or middle school clears it. The reason is kept in the audit log.
/// </summary>
public sealed class UpdateStudentRecordRequest
{
    [Required, MaxLength(StudentManageLimits.Name)]
    public string FirstName { get; set; } = string.Empty;

    [MaxLength(StudentManageLimits.Name)]
    public string? MiddleName { get; set; }

    [Required, MaxLength(StudentManageLimits.Name)]
    public string LastName { get; set; } = string.Empty;

    [MaxLength(StudentManageLimits.Suffix)]
    public string? Suffix { get; set; }

    [Required]
    public DateOnly? DateOfBirth { get; set; }

    /// <summary>The DESE organization code of an active high school, or the student's current school.</summary>
    [Required, MaxLength(10)]
    public string HighSchoolCode { get; set; } = string.Empty;

    [Required, Range(StudentManageLimits.FirstGraduationYear, StudentManageLimits.LastGraduationYear)]
    public int? GraduationYear { get; set; }

    /// <summary>Used only for the identity questions; never shown in the portal.</summary>
    [MaxLength(StudentManageLimits.MiddleSchool)]
    public string? MiddleSchoolName { get; set; }

    [Required, MaxLength(ReferenceFieldRules.AddressLineMax)]
    public string AddressLine1 { get; set; } = string.Empty;

    [MaxLength(ReferenceFieldRules.AddressLineMax)]
    public string? AddressLine2 { get; set; }

    [Required, MaxLength(StudentManageLimits.City)]
    public string City { get; set; } = string.Empty;

    [Required, RegularExpression(ReferenceFieldRules.StatePattern, ErrorMessage = ReferenceFieldRules.StateMessage)]
    public string State { get; set; } = string.Empty;

    [Required, RegularExpression(ReferenceFieldRules.PostalCodePattern, ErrorMessage = ReferenceFieldRules.PostalCodeMessage)]
    public string PostalCode { get; set; } = string.Empty;

    [Required]
    public string Reason { get; set; } = string.Empty;
}
