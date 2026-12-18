using System.ComponentModel.DataAnnotations;
using MyMassFuture.Shared.DTOs.Auth;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.DTOs.Records;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Students;

// The Student 360 tabs (DHE_CONSOLE_PLAN.md sections 8.2 and 8.3). DHE staff only.

/// <summary>The contact fields staff may change through Edit contact, as they are now.</summary>
public sealed record StudentContactDto(string? PreferredName, string? Email, string? MobilePhone, bool SmsOptIn, string PreferredLanguage);

/// <summary>The DESE home address and middle school, read-only. The identity questions are answered from these.</summary>
public sealed record StudentDeseFactsDto(
    string AddressLine1, string? AddressLine2, string City, string State, string PostalCode, string? MiddleSchoolName);

/// <summary>
/// The school record fields staff may change through Edit record, as they are now (the address and middle school are in
/// <see cref="StudentDeseFactsDto"/>).
/// </summary>
public sealed record StudentRecordDto(
    string FirstName, string? MiddleName, string LastName, string? Suffix, DateOnly DateOfBirth, string HighSchoolCode, int GraduationYear);

/// <summary><c>GET /api/console/students/{id}/profile</c> and the result of <c>PUT .../contact</c> and <c>PUT .../record</c>.</summary>
public sealed class StudentProfileTabDto
{
    /// <summary>The full SASID, staff only.</summary>
    public string Sasid { get; init; } = string.Empty;

    /// <summary>The student's resolved profile template, read-only, Hidden and DHE-only questions included; null when no template is published.</summary>
    public ProfileFormDto? Form { get; init; }

    /// <summary>The bound fields staff may change through Edit contact.</summary>
    public IReadOnlyList<string> StaffEditableFields { get; init; } = [];

    public StudentContactDto Contact { get; init; } = new(null, null, null, false, string.Empty);

    /// <summary>The names, date of birth, high school and graduation year Edit record changes.</summary>
    public StudentRecordDto Record { get; init; } = new(string.Empty, null, string.Empty, null, default, string.Empty, 0);

    /// <summary>The home address and middle school from DESE (staff only; the portal never shows the middle school).</summary>
    public StudentDeseFactsDto Dese { get; init; } = new(string.Empty, null, string.Empty, string.Empty, string.Empty, null);
}

/// <summary>A claim row: the Student 360 Claims tab and, later, the console Claims grid.</summary>
public sealed record ConsoleClaimRowDto(
    Guid Id,
    string ClaimNumber,
    StudentRef Student,
    InstitutionRef Institution,
    string? ProgramName,
    ClaimStatus Status,
    HousingInterest? HousingInterest,
    DateTime? SubmittedAt,
    DeliveryStatus? DeliveryStatus);

/// <summary>One guardian access row on the Student 360 Guardians tab.</summary>
public sealed class ConsoleGuardianAccessDto
{
    public Guid Id { get; init; }

    /// <summary>Null until the invite is accepted.</summary>
    public string? GuardianName { get; init; }
    public string InviteEmail { get; init; } = string.Empty;

    /// <summary>The relationship's label (lookup list Relationship).</summary>
    public string Relationship { get; init; } = string.Empty;
    public GuardianAccessStatus Status { get; init; }
    public bool CanSeeOffers { get; init; }
    public bool CanSeeClaimStatus { get; init; }
    public bool CanGetReminders { get; init; }
    public DateTime? InvitedAt { get; init; }
    public DateTime? AcceptedAt { get; init; }
    public DateTime? RevokedAt { get; init; }

    /// <summary>When the secure link stops working; a lapsed link needs a new one from the student.</summary>
    public DateTime? ExpiresAt { get; init; }

    /// <summary>The last time the guardian opened the link; null until the first time.</summary>
    public DateTime? LastOpenedAt { get; init; }

    /// <summary>The consent the student asked this guardian for, newest first: which claim, and what they answered.</summary>
    public IReadOnlyList<ConsoleConsentRequestDto> ConsentRequests { get; init; } = [];

    /// <summary>The guardian's My details answers, read-only; null when there are none.</summary>
    public ProfileFormDto? Details { get; init; }
}

/// <summary>One consent request on the Guardians tab (E22).</summary>
public sealed record ConsoleConsentRequestDto(string ClaimNumber, ConsentRequestStatus Status, DateTime RequestedAt, DateTime? RespondedAt, string? TypedName);

/// <summary>
/// <c>PUT /api/console/students/{id}/contact</c>: replaces the contact fields. Empty preferred name, email or mobile phone clears it.
/// The language must be an active value of the Language list; the reason is kept in the audit log.
/// </summary>
public sealed class UpdateStudentContactRequest
{
    [MaxLength(StudentContactLimits.PreferredName)]
    public string? PreferredName { get; set; }

    [EmailAddress, MaxLength(AuthFieldLimits.Email)]
    public string? Email { get; set; }

    [MaxLength(AuthFieldLimits.Phone)]
    [RegularExpression(AuthFieldLimits.PhonePattern, ErrorMessage = AuthFieldLimits.PhoneMessage)]
    public string? MobilePhone { get; set; }

    public bool SmsOptIn { get; set; }

    [Required, MaxLength(StudentContactLimits.Language)]
    public string PreferredLanguage { get; set; } = string.Empty;

    [Required]
    public string Reason { get; set; } = string.Empty;
}

/// <summary>
/// <c>GET /api/console/students/{id}/tasks-documents</c>: the student's checklist (as the portal shows it), the files they and
/// DHE added, and the document requests made of them, newest first.
/// </summary>
public sealed record StudentTasksDocumentsTabDto(
    IReadOnlyList<TaskDto> Tasks, IReadOnlyList<StudentDocumentDto> Documents, IReadOnlyList<ConsoleDocumentRequestDto> Requests);

/// <summary>Column limits of the student contact fields (StudentConfiguration).</summary>
public static class StudentContactLimits
{
    public const int PreferredName = 60;
    public const int Language = 5;
}
