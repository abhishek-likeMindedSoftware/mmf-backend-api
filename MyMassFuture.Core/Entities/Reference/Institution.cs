using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>A Massachusetts public college (02-data-model.md section 1).</summary>
public class Institution : BaseEntity
{
    /// <summary>DHE institution code, e.g. <c>SSU</c>. Unique.</summary>
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public string ShortName { get; set; } = string.Empty;

    /// <summary>Used in portal routes: <c>salem-state</c>. Unique.</summary>
    public string Slug { get; set; } = string.Empty;

    public InstitutionSegment Segment { get; set; }
    public Region Region { get; set; }

    /// <summary>Street address of the main campus. Null on colleges saved before addresses were kept; the console asks for it on the next save.</summary>
    public string? AddressLine1 { get; set; }

    public string? AddressLine2 { get; set; }
    public string City { get; set; } = string.Empty;

    /// <summary>Two-letter US state code, e.g. <c>MA</c>.</summary>
    public string? State { get; set; }

    /// <summary>ZIP code: 5 digits, or ZIP+4.</summary>
    public string? PostalCode { get; set; }

    public decimal Latitude { get; set; }
    public decimal Longitude { get; set; }
    public bool HousingAvailable { get; set; }

    /// <summary>
    /// When true, a student claiming a spot here may choose more than one program (<see cref="Claim.ProgramChoices"/>).
    /// False (the default) keeps the claim to one program.
    /// </summary>
    public bool AllowMultiplePrograms { get; set; }

    /// <summary>In Direct Admissions this year.</summary>
    public bool IsParticipating { get; set; }

    public bool IsActive { get; set; } = true;
    public string? WebsiteUrl { get; set; }
    public string? AdmissionsEmail { get; set; }
    public string? AdmissionsPhone { get; set; }
    public string? Overview { get; set; }

    /// <summary>The college's campus photo (an address the portal can load); null until DHE adds one, and the portal then draws a campus picture instead.</summary>
    public string? ImageUrl { get; set; }

    /// <summary>Bullets, one per line.</summary>
    public string? Highlights { get; set; }

    /// <summary>Sample figure.</summary>
    public int? UndergraduateEnrollment { get; set; }

    public ICollection<Program> Programs { get; set; } = [];
    public ICollection<InstitutionChannel> Channels { get; set; } = [];
}
