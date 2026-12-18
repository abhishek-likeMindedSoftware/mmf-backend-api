using MyMassFuture.Application.Common;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>
/// Step 1 of the seed (adds the rows; the caller saves): institutions, the term and high schools from <c>Documents/seed</c>, then interest areas, programs,
/// the lookup lists (every list, also the profile choice lists whose values step 4 adds), lookups and the program settings row (06-seed-data.md, STUDENT_GUARDIAN_PORTAL_PLAN.md section 10.5 and 10.6).
/// </summary>
internal static class ReferenceDataSeed
{
    // Interest area codes; names and order from STUDENT_GUARDIAN_PORTAL_PLAN.md section 10.6.
    public const string Business = "BUSINESS";
    public const string Health = "HEALTH";
    public const string Stem = "STEM";
    public const string Education = "EDUCATION";
    public const string Arts = "ARTS";
    public const string SocialSciences = "SOCIAL_SCIENCES";
    public const string Trades = "TRADES";
    public const string Undecided = "UNDECIDED";

    private static readonly (string Code, string Name)[] InterestAreas =
    [
        (Business, "Business"), (Health, "Health"), (Stem, "STEM"), (Education, "Education"), (Arts, "Arts"),
        (SocialSciences, "Social sciences"), (Trades, "Trades and technology"), (Undecided, "Undecided"),
    ];

    // Salem State's list is fixed: the demo claim picks Biology (BS), and Nursing shows the eligibility rule.
    private static readonly ProgramSeed[] SalemStatePrograms =
    [
        new("BIO-BS", "Biology (BS)", Credential.Bachelor, Stem, true),
        new("BUS-BS", "Business Administration (BS)", Credential.Bachelor, Business, true),
        new("PSY-BA", "Psychology (BA)", Credential.Bachelor, SocialSciences, true),
        new("CS-BS", "Computer Science (BS)", Credential.Bachelor, Stem, true),
        new("EDU-BS", "Elementary Education (BS)", Credential.Bachelor, Education, true),
        new("ART-BFA", "Art and Design (BFA)", Credential.Bachelor, Arts, true),
        new("NUR-BSN", "Nursing (BSN)", Credential.Bachelor, Health, false),
    ];

    private static readonly ProgramSeed[] UniversityPrograms =
    [
        .. SalemStatePrograms,
        new("CJ-BS", "Criminal Justice (BS)", Credential.Bachelor, SocialSciences, true),
        new("COM-BA", "Communication (BA)", Credential.Bachelor, Arts, true),
        new("ME-BS", "Mechanical Engineering (BS)", Credential.Bachelor, Stem, true),
        new("PH-BS", "Public Health (BS)", Credential.Bachelor, Health, true),
        new("HIS-BA", "History (BA)", Credential.Bachelor, SocialSciences, true),
        new("EXP-BA", "Exploratory Studies (BA)", Credential.Bachelor, Undecided, true),
    ];

    private static readonly ProgramSeed[] CommunityCollegePrograms =
    [
        new("LA-AA", "Liberal Arts (AA)", Credential.Associate, Undecided, true),
        new("BUS-AS", "Business Administration (AS)", Credential.Associate, Business, true),
        new("NUR-ADN", "Nursing (ADN)", Credential.Associate, Health, false),
        new("CIS-AS", "Computer Information Systems (AS)", Credential.Associate, Stem, true),
        new("ECE-AS", "Early Childhood Education (AS)", Credential.Associate, Education, true),
        new("BIO-AS", "Biology (AS)", Credential.Associate, Stem, true),
        new("CJ-AS", "Criminal Justice (AS)", Credential.Associate, SocialSciences, true),
        new("GD-AS", "Graphic Design (AS)", Credential.Associate, Arts, true),
        new("ENG-AS", "Engineering Science (AS)", Credential.Associate, Stem, true),
        new("AUTO-CERT", "Automotive Technology (Certificate)", Credential.Certificate, Trades, true),
        new("HVAC-CERT", "HVAC Technology (Certificate)", Credential.Certificate, Trades, true),
        new("MA-CERT", "Medical Assisting (Certificate)", Credential.Certificate, Health, true),
    ];

    /// <summary>The Priority lookup codes, in display order.</summary>
    public static readonly string[] PriorityCodes = ["Cost", "DistanceFromHome", "Housing", "ProgramFit", "Size", "Transfer"];

    private static readonly (string Category, string[] Values)[] Lookups =
    [
        (LookupCategories.Priority, PriorityCodes),
        (LookupCategories.Relationship, ["Mother", "Father", "Guardian", "Grandparent", "Other"]),
        (LookupCategories.WithdrawReason, ["ChoseAnotherCollege", "NotAttending", "Deferring", "Other"]),
        (LookupCategories.CorrectionReason, ["LegalNameChange", "Typo", "Moved", "Other"]),
    ];

    private static readonly Dictionary<string, string> LookupLabels = new(StringComparer.Ordinal)
    {
        ["Cost"] = "Cost", ["DistanceFromHome"] = "Distance from home", ["Housing"] = "Housing", ["ProgramFit"] = "Program fit",
        ["Size"] = "Size", ["Transfer"] = "Transfer options", ["Mother"] = "Mother", ["Father"] = "Father", ["Guardian"] = "Guardian",
        ["Grandparent"] = "Grandparent", ["Other"] = "Other", ["ChoseAnotherCollege"] = "I chose another college",
        ["NotAttending"] = "I am not going to college this fall", ["Deferring"] = "I am starting later", ["LegalNameChange"] = "Legal name change",
        ["Typo"] = "Typing error", ["Moved"] = "I moved",
    };

    private static readonly (string Code, string Label)[] Languages =
        [("en", "English"), ("es", "Spanish"), ("zh", "Chinese"), ("ar", "Arabic"), ("ru", "Russian")];

    public static async Task<ReferenceData> AddAsync(MyMassFutureDbContext db, string dataDirectory, Random random, CancellationToken cancellationToken)
    {
        var institutions = (await SeedCsv.ReadAsync(dataDirectory, "institutions.csv", cancellationToken)).Select(r => new Institution
        {
            Code = r.Text("code"),
            Name = r.Text("name"),
            ShortName = r.Text("short_name"),
            Slug = r.Text("slug"),
            Segment = r.Enum<InstitutionSegment>("segment"),
            Region = r.Enum<Region>("region"),
            City = r.Text("city"),
            Latitude = r.Decimal("latitude"),
            Longitude = r.Decimal("longitude"),
            HousingAvailable = r.Bool("housing_available"),
            IsParticipating = r.Bool("is_participating"),
        }).ToList();

        var terms = (await SeedCsv.ReadAsync(dataDirectory, "terms.csv", cancellationToken)).Select(r => new Term
        {
            Code = r.Text("code"),
            Name = r.Text("name"),
            StartDate = r.Date("start_date"),
            ClaimWindowOpensAt = EasternTime.ToUtc(r.EasternDateTime("claim_window_opens_at_et")),
            ClaimDeadlineAt = EasternTime.ToUtc(r.EasternDateTime("claim_deadline_at_et")),
            ChangeSelectionDeadlineAt = EasternTime.ToUtc(r.EasternDateTime("change_selection_deadline_at_et")),
            IsCurrent = r.Bool("is_current"),
        }).ToList();

        var highSchools = (await SeedCsv.ReadAsync(dataDirectory, "high_schools.csv", cancellationToken)).Select(r => new HighSchool
        {
            DeseOrgCode = r.Text("dese_org_code"),
            Name = r.Text("name"),
            District = r.Text("district"),
            City = r.Text("city"),
        }).ToList();

        var interestAreas = InterestAreas
            .Select((a, i) => new InterestArea { Code = a.Code, Name = a.Name, SortOrder = i + 1 })
            .ToDictionary(a => a.Code, StringComparer.Ordinal);

        db.Institutions.AddRange(institutions);
        db.Terms.AddRange(terms);
        db.HighSchools.AddRange(highSchools);
        db.InterestAreas.AddRange(interestAreas.Values);
        db.Programs.AddRange(institutions.SelectMany(i => ProgramsFor(i, interestAreas, random)));
        db.LookupValues.AddRange(LookupRows(LookupCategorySeed.Add(db)));
        db.ProgramSettings.Add(ProgramSettings());

        return new ReferenceData(institutions, highSchools, interestAreas);
    }

    /// <summary>6 to 12 programs per college; Salem State gets its fixed list.</summary>
    private static IEnumerable<Program> ProgramsFor(Institution institution, IReadOnlyDictionary<string, InterestArea> areas, Random random)
    {
        var choices = institution.Code == "SSU"
            ? SalemStatePrograms
            : (institution.Segment == InstitutionSegment.CommunityCollege ? CommunityCollegePrograms : UniversityPrograms)
                .OrderBy(_ => random.Next())
                .Take(random.Next(6, 13))
                .OrderBy(p => p.Code, StringComparer.Ordinal)
                .ToArray();

        return choices.Select(p => new Program
        {
            Institution = institution,
            Code = p.Code,
            Name = p.Name,
            Credential = p.Credential,
            InterestArea = areas[p.InterestArea],
            DirectAdmissionEligible = p.DirectAdmissionEligible,
        });
    }

    private static IEnumerable<LookupValue> LookupRows(IReadOnlyDictionary<string, LookupCategory> lists)
    {
        foreach (var (category, values) in Lookups)
        {
            for (var i = 0; i < values.Length; i++)
            {
                yield return new LookupValue { LookupCategory = lists[category], Code = values[i], Label = LookupLabels[values[i]], SortOrder = i + 1 };
            }
        }

        for (var i = 0; i < Languages.Length; i++)
        {
            yield return new LookupValue { LookupCategory = lists[LookupCategories.Language], Code = Languages[i].Code, Label = Languages[i].Label, SortOrder = i + 1 };
        }
    }

    /// <summary>The defaults from 02-data-model.md; every setting is still a working assumption (FR 84.2).</summary>
    private static ProgramSetting ProgramSettings() => new()
    {
        SupportPhone = "(617) 555-0100",
        SupportEmail = "directadmissions@example.org",
        AssumptionFields = string.Join(',',
            nameof(ProgramSetting.MaxActiveClaims), nameof(ProgramSetting.AllowChangeSelection), nameof(ProgramSetting.AllowWithdrawal),
            nameof(ProgramSetting.AllowClaimAfterWithdrawal), nameof(ProgramSetting.RemindersEnabled), nameof(ProgramSetting.GuardianConsentRequiredUnder18),
            nameof(ProgramSetting.ReminderDaysBeforeDeadline), nameof(ProgramSetting.FindRecordMaxAttempts), nameof(ProgramSetting.IdentityQuestionsPerSet),
            nameof(ProgramSetting.IdentityMaxFailedSets), nameof(ProgramSetting.InviteExpiryDays), nameof(ProgramSetting.DeliveryMaxAttempts),
            nameof(ProgramSetting.UploadMaxMegabytes), nameof(ProgramSetting.AllowedUploadTypes), nameof(ProgramSetting.SupportPhone),
            nameof(ProgramSetting.SupportEmail)),
    };

    private sealed record ProgramSeed(string Code, string Name, Credential Credential, string InterestArea, bool DirectAdmissionEligible);
}

/// <summary>The reference rows later steps need.</summary>
internal sealed record ReferenceData(
    IReadOnlyList<Institution> Institutions,
    IReadOnlyList<HighSchool> HighSchools,
    IReadOnlyDictionary<string, InterestArea> InterestAreas);
