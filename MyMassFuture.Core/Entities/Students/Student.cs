using MyMassFuture.Core.Auditing;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>
/// The Common Student Profile: the DESE record a student links to. The DESE fields stay typed columns (matching,
/// identity questions, offer files and deliveries need them); configurable questions live in profile templates.
/// </summary>
public class Student : BaseEntity
{
    /// <summary>Unique. Shown masked (last four); masked in AuditLog.</summary>
    [AuditMask(AuditMaskKind.LastFour)]
    public string Sasid { get; set; } = string.Empty;

    public string FirstName { get; set; } = string.Empty;
    public string? MiddleName { get; set; }
    public string LastName { get; set; } = string.Empty;
    public string? Suffix { get; set; }

    /// <summary>Used in greetings.</summary>
    public string? PreferredName { get; set; }

    /// <summary>Masked to the year in AuditLog.</summary>
    [AuditMask(AuditMaskKind.YearOnly)]
    public DateOnly DateOfBirth { get; set; }

    public Guid HighSchoolId { get; set; }
    public HighSchool HighSchool { get; set; } = null!;

    public int GraduationYear { get; set; }

    /// <summary>Identity questions only; never shown in the portal, shown to DHE staff on Student 360.</summary>
    public string? MiddleSchoolName { get; set; }

    public string AddressLine1 { get; set; } = string.Empty;
    public string? AddressLine2 { get; set; }
    public string City { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string PostalCode { get; set; } = string.Empty;
    public string? Email { get; set; }

    /// <summary>E.164.</summary>
    public string? MobilePhone { get; set; }

    public bool SmsOptIn { get; set; }

    /// <summary>en, es, zh, ar, ru.</summary>
    public string PreferredLanguage { get; set; } = "en";

    public LinkStatus LinkStatus { get; set; } = LinkStatus.NotLinked;

    /// <summary>The account linked to this record (set by linking). Unique when not null.</summary>
    public Guid? UserId { get; set; }
    public AppUser? User { get; set; }

    public DateTime? LinkedAt { get; set; }

    /// <summary>Recalculated on save from the resolved Student profile template.</summary>
    public int ProfileCompletenessPercent { get; set; }

    /// <summary>The DESE source key. Unique when not null.</summary>
    public string? DeseRecordId { get; set; }

    public DateTime? LastDeseSyncAt { get; set; }
    public bool IsActive { get; set; } = true;

    public StudentPreference? Preference { get; set; }
}
