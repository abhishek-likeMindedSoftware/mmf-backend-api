using Bogus;
using MyMassFuture.Application.Common;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.Enums;
using NameGender = Bogus.DataSets.Name.Gender;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>
/// Step 4 of the seed (adds the rows; the caller saves): the student personas, Ana's guardian access, and the generated
/// class of 2027 (06-seed-data.md "Personas" and "Volume targets"). By default a generated student is a DESE record with an
/// email and a phone and nothing else: no account, not linked. DHE invites them by email and they register in the portal,
/// as in production (InvitationService). Only the personas have accounts. With <c>Seed:GeneratedStudentAccounts</c> on
/// (the service tests), the generated students instead get accounts, link attempts and preferences so that claims,
/// corrections and work items can be built on them.
/// Offers come in task B5, claims and work items in B6.
/// </summary>
internal sealed class StudentSeed
{
    public const int GraduationYear = 2027;
    public const int TotalStudents = 400;
    public const int PersonaStudents = 3;
    public const int LinkedStudents = 310;
    public const int LockedStudents = 6;
    public const int NotLinkedStudents = TotalStudents - LinkedStudents - LockedStudents;

    /// <summary>With generated accounts: not-linked records whose owners have an account and searched twice with details that do not match.</summary>
    public const int UnmatchedAccounts = 14;

    public const string MayaSasid = "1012345678";
    public const string JordanSasid = "1023456789";
    public const string LinSasid = "1034567890";

    private const long FirstGeneratedSasid = 1_100_000_000;
    private const int SasidStep = 37;
    private const string State = "MA";
    private const double LinkedByDheShare = 0.05;
    private const double FailedSetBeforePassShare = 0.15;
    private const double OnboardingCompletedShare = 0.85;
    private const double OnboardingSkippedShare = 0.10;
    private const int StreetsPerCity = 12;
    private const int MiddleSchoolsPerCity = 3;

    // Postal code and area code of each demo high school's city (high_schools.csv).
    private static readonly Dictionary<string, (string PostalCode, string AreaCode)> Cities = new(StringComparer.Ordinal)
    {
        ["Lawrence"] = ("01841", "978"),
        ["Brockton"] = ("02301", "508"),
        ["Quincy"] = ("02171", "617"),
        ["Lowell"] = ("01852", "978"),
        ["Haverhill"] = ("01830", "978"),
        ["Worcester"] = ("01604", "508"),
        ["Springfield"] = ("01109", "413"),
        ["New Bedford"] = ("02740", "508"),
    };

    private static readonly string[] SchoolHistoryQuestions =
        [IdentityQuestionCodes.HighSchool, IdentityQuestionCodes.MiddleSchool, IdentityQuestionCodes.GraduationYear];

    private static readonly string[] AllQuestions =
        [.. SchoolHistoryQuestions, IdentityQuestionCodes.Street, IdentityQuestionCodes.City, IdentityQuestionCodes.PhoneLast4];

    private static readonly string[] Languages = ["en", "es", "zh", "ar", "ru"];
    private static readonly float[] LanguageWeights = [0.70f, 0.20f, 0.04f, 0.02f, 0.04f];

    private readonly MyMassFutureDbContext _db;
    private readonly SeedAccounts _accounts;
    private readonly ReferenceData _reference;
    private readonly Faker _faker;
    private readonly DateTime _now;
    private readonly bool _withAccounts;
    private readonly HighSchool[] _schools;
    private readonly Dictionary<string, string[]> _streets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string[]> _middleSchools = new(StringComparer.Ordinal);
    private int _generatedCount;

    public StudentSeed(MyMassFutureDbContext db, SeedAccounts accounts, ReferenceData reference, Faker faker, DateTime now, bool withAccounts)
    {
        _withAccounts = withAccounts;
        _db = db;
        _accounts = accounts;
        _reference = reference;
        _faker = faker;
        _now = now;
        _schools = [.. reference.HighSchools];

        foreach (var city in reference.HighSchools.Select(h => h.City).Distinct(StringComparer.Ordinal))
        {
            if (!Cities.ContainsKey(city))
            {
                throw new InvalidOperationException($"high_schools.csv: the seed has no postal code for the city '{city}'.");
            }

            _streets[city] = Enumerable.Range(0, StreetsPerCity).Select(_ => faker.Address.StreetName()).Distinct().ToArray();
            _middleSchools[city] = Enumerable.Range(0, MiddleSchoolsPerCity).Select(_ => $"{faker.Name.LastName()} Middle School").Distinct().ToArray();
        }
    }

    public void Add()
    {
        AddPersonas();

        if (_withAccounts)
        {
            AddGeneratedWithAccounts();
            return;
        }

        // The personas are Maya (linked), Jordan (not linked) and Lin (locked); everyone else only has a record.
        for (var i = 0; i < TotalStudents - PersonaStudents; i++)
        {
            var student = NewRecord(_faker.PickRandom(_schools));
            student.Email = _accounts.ReserveEmail(student.FirstName, student.LastName);
        }
    }

    private void AddGeneratedWithAccounts()
    {
        // The personas are one linked (Maya), one not linked (Jordan) and one locked (Lin) record.
        for (var i = 0; i < LinkedStudents - 1; i++)
        {
            AddLinkedStudent(NewRecord(_faker.PickRandom(_schools)));
        }

        for (var i = 0; i < LockedStudents - 1; i++)
        {
            var student = NewRecord(_faker.PickRandom(_schools));
            student.LinkStatus = LinkStatus.Locked;
            AddLockedAttempts(NewStudentAccount(student), student);
        }

        for (var i = 0; i < NotLinkedStudents - 1; i++)
        {
            var student = NewRecord(_faker.PickRandom(_schools));
            if (i < UnmatchedAccounts)
            {
                AddNoMatchAttempts(NewStudentAccount(student), student);
            }
        }
    }

    // ---------------------------------------------------------------- Personas

    private void AddPersonas()
    {
        // Maya: linked, onboarding done, Cost then Housing, STEM, on campus. Her guardian is Ana.
        var maya = NewRecord(School("DEMO0001"), MayaSasid);
        maya.FirstName = "Maya";
        maya.MiddleName = null;
        maya.LastName = "Santos";
        maya.PreferredName = "Maya";
        maya.DateOfBirth = new DateOnly(2009, 6, 2);
        maya.AddressLine1 = "12 Example St";
        maya.AddressLine2 = null;
        maya.MiddleSchoolName = _middleSchools[maya.City][0];
        maya.MobilePhone = "+19785550142";
        maya.SmsOptIn = true;
        maya.PreferredLanguage = "en";

        var mayaUser = _accounts.AddPersona("maya");
        var linkedAt = _now.AddDays(-10);
        Link(maya, mayaUser, LinkStatus.LinkedByVerification, linkedAt);
        AddVerifiedAttempts(mayaUser, maya, failedSetFirst: false);
        var preference = new StudentPreference
        {
            Student = maya,
            Priority1Code = "Cost",
            Priority2Code = "Housing",
            HousingInterest = HousingInterest.OnCampus,
            OnboardingStep = 3,
            OnboardingCompletedAt = linkedAt.AddMinutes(6),
        };
        preference.InterestAreas.Add(_reference.InterestAreas[ReferenceDataSeed.Stem]);
        _db.StudentPreferences.Add(preference);
        maya.ProfileCompletenessPercent = CompletenessPercent(maya, preference);

        var anaUser = _accounts.AddPersona("ana");
        var ana = new Guardian { FirstName = "Ana", LastName = "Santos", Email = anaUser.Email, MobilePhone = "+19785550187", User = anaUser };
        _db.Guardians.Add(ana);
        _db.GuardianAccesses.Add(new GuardianAccess
        {
            Student = maya,
            Guardian = ana,
            InviteEmail = anaUser.Email,
            RelationshipCode = "Mother",
            Status = GuardianAccessStatus.Active,
            CanSeeOffers = true,
            CanSeeClaimStatus = true,
            CanGetReminders = true,
            // The invite was accepted, so the token is spent; only a hash of a discarded value is kept.
            InviteTokenHash = SecureToken.Hash(SecureToken.Create()),
            InvitedAt = linkedAt.AddDays(1),
            ExpiresAt = linkedAt.AddDays(15),
            AcceptedAt = linkedAt.AddDays(2),
        });

        // Jordan: an account and a record that are not linked yet. The identity answers are Brockton High School, 2027 and
        // Brockton (and 45 Sample Ave); no middle school or phone on file, so those questions are never drawn.
        var jordan = NewRecord(School("DEMO0002"), JordanSasid);
        jordan.FirstName = "Jordan";
        jordan.MiddleName = null;
        jordan.LastName = "Pierre";
        jordan.DateOfBirth = new DateOnly(2008, 11, 14);
        jordan.AddressLine1 = "45 Sample Ave";
        jordan.AddressLine2 = null;
        jordan.PostalCode = "02301";
        jordan.MiddleSchoolName = null;
        jordan.MobilePhone = null;
        jordan.SmsOptIn = false;
        jordan.PreferredLanguage = "en";
        _accounts.AddPersona("jordan");

        // Lin: locked after three failed identity question sets.
        var lin = NewRecord(School("DEMO0003"), LinSasid);
        lin.FirstName = "Lin";
        lin.MiddleName = null;
        lin.LastName = "Chen";
        lin.DateOfBirth = new DateOnly(2009, 2, 20);
        lin.LinkStatus = LinkStatus.Locked;
        AddLockedAttempts(_accounts.AddPersona("lin"), lin);
    }

    private HighSchool School(string deseOrgCode) =>
        _reference.HighSchools.SingleOrDefault(h => h.DeseOrgCode == deseOrgCode)
        ?? throw new InvalidOperationException($"high_schools.csv has no school {deseOrgCode}, which a persona needs.");

    // ---------------------------------------------------------------- Generated students

    /// <summary>A DESE record for a member of the class of 2027 at <paramref name="school"/>, not linked and without an account.</summary>
    private Student NewRecord(HighSchool school, string? sasid = null)
    {
        sasid ??= (FirstGeneratedSasid + (long)_generatedCount++ * SasidStep).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var (postalCode, areaCode) = Cities[school.City];
        var gender = _faker.PickRandom<NameGender>();
        var hasPhone = _faker.Random.Bool(0.75f);

        var student = new Student
        {
            Sasid = sasid,
            FirstName = _faker.Name.FirstName(gender),
            MiddleName = _faker.Random.Bool(0.4f) ? _faker.Name.FirstName(gender) : null,
            LastName = _faker.Name.LastName(),
            DateOfBirth = new DateOnly(GraduationYear - 19, 9, 1).AddDays(_faker.Random.Int(0, 364)),
            HighSchool = school,
            GraduationYear = GraduationYear,
            MiddleSchoolName = _faker.Random.Bool(0.9f) ? _faker.PickRandom(_middleSchools[school.City]) : null,
            AddressLine1 = $"{_faker.Random.Int(1, 999)} {_faker.PickRandom(_streets[school.City])}",
            AddressLine2 = _faker.Random.Bool(0.15f) ? $"Apt {_faker.Random.Int(1, 30)}" : null,
            City = school.City,
            State = State,
            PostalCode = postalCode,
            // 555-0100 to 555-0199 are the numbers set aside for fiction.
            MobilePhone = hasPhone ? $"+1{areaCode}5550{_faker.Random.Int(100, 199)}" : null,
            SmsOptIn = hasPhone && _faker.Random.Bool(),
            PreferredLanguage = _faker.Random.WeightedRandom(Languages, LanguageWeights),
            DeseRecordId = $"DESE-{sasid}",
            LastDeseSyncAt = _now,
        };
        _db.Students.Add(student);
        return student;
    }

    private void AddLinkedStudent(Student student)
    {
        var user = NewStudentAccount(student);
        var linkedAt = _now.AddDays(-_faker.Random.Double(1, 13));
        if (_faker.Random.Bool((float)LinkedByDheShare))
        {
            // Two searches that found nothing, then DHE staff linked the record.
            AddNoMatchAttempts(user, student);
            Link(student, user, LinkStatus.LinkedByDhe, linkedAt);
        }
        else
        {
            AddVerifiedAttempts(user, student, failedSetFirst: _faker.Random.Bool((float)FailedSetBeforePassShare));
            Link(student, user, LinkStatus.LinkedByVerification, linkedAt);
        }

        if (_faker.Random.Bool(0.6f))
        {
            student.PreferredName = student.FirstName;
        }

        var preference = new StudentPreference { Student = student };
        var onboarding = _faker.Random.Double();
        if (onboarding < OnboardingCompletedShare)
        {
            var priorities = _faker.Random.Shuffle(ReferenceDataSeed.PriorityCodes).Take(3).ToArray();
            preference.Priority1Code = priorities[0];
            preference.Priority2Code = priorities[1];
            preference.Priority3Code = priorities[2];
            foreach (var area in _faker.Random.Shuffle(_reference.InterestAreas.Values).Take(_faker.Random.Int(1, 2)))
            {
                preference.InterestAreas.Add(area);
            }

            preference.HousingInterest = _faker.PickRandom<HousingInterest>();
            preference.OnboardingStep = 3;
            preference.OnboardingCompletedAt = linkedAt.AddMinutes(_faker.Random.Int(2, 30));
        }
        else if (onboarding < OnboardingCompletedShare + OnboardingSkippedShare)
        {
            preference.OnboardingStep = _faker.Random.Int(0, 2);
            preference.OnboardingSkippedAt = linkedAt.AddMinutes(_faker.Random.Int(1, 10));
        }
        else
        {
            preference.OnboardingStep = _faker.Random.Int(1, 2);
        }

        _db.StudentPreferences.Add(preference);
        student.ProfileCompletenessPercent = CompletenessPercent(student, preference);
    }

    private AppUser NewStudentAccount(Student student) =>
        _accounts.AddGenerated(_accounts.UniqueEmail(student.FirstName, student.LastName), student.FirstName, student.LastName, RoleConstants.Student);

    private static void Link(Student student, AppUser user, LinkStatus status, DateTime linkedAt)
    {
        student.User = user;
        student.Email = user.Email;
        student.LinkStatus = status;
        student.LinkedAt = linkedAt;
    }

    /// <summary>
    /// The share of the default profile's required answers that are filled in: preferred name, email, mobile, SMS choice,
    /// language, priorities and interest areas (03-business-rules.md section 2). Recalculated from the profile template
    /// once it exists (task B7a).
    /// </summary>
    private static int CompletenessPercent(Student student, StudentPreference preference)
    {
        bool[] answered =
        [
            !string.IsNullOrWhiteSpace(student.PreferredName),
            !string.IsNullOrWhiteSpace(student.Email),
            !string.IsNullOrWhiteSpace(student.MobilePhone),
            true, // SMS choice: a yes or no is always set
            !string.IsNullOrWhiteSpace(student.PreferredLanguage),
            preference.Priority1Code is not null,
            preference.InterestAreas.Count > 0,
        ];
        return answered.Count(a => a) * 100 / answered.Length;
    }

    // ---------------------------------------------------------------- Link attempts (never any answers)

    private void AddVerifiedAttempts(AppUser user, Student student, bool failedSetFirst)
    {
        _db.LinkAttempts.Add(FindAttempt(user, student, student.LastName, student.DateOfBirth, LinkResult.Matched));
        var failedSets = 0;
        if (failedSetFirst)
        {
            _db.LinkAttempts.Add(VerifyAttempt(user, student, LinkResult.Failed, ++failedSets));
        }

        _db.LinkAttempts.Add(VerifyAttempt(user, student, LinkResult.Passed, failedSets));
    }

    private void AddLockedAttempts(AppUser user, Student student)
    {
        _db.LinkAttempts.Add(FindAttempt(user, student, student.LastName, student.DateOfBirth, LinkResult.Matched));
        _db.LinkAttempts.Add(VerifyAttempt(user, student, LinkResult.Failed, 1));
        _db.LinkAttempts.Add(VerifyAttempt(user, student, LinkResult.Failed, 2));
        _db.LinkAttempts.Add(VerifyAttempt(user, student, LinkResult.Locked, 3));
    }

    /// <summary>Two searches with a misspelled last name; the second also has the wrong date of birth.</summary>
    private void AddNoMatchAttempts(AppUser user, Student student)
    {
        var misspelled = Misspell(student.LastName);
        _db.LinkAttempts.Add(FindAttempt(user, null, misspelled, student.DateOfBirth, LinkResult.NoMatch, student.FirstName));
        _db.LinkAttempts.Add(FindAttempt(user, null, misspelled, student.DateOfBirth.AddDays(1), LinkResult.NoMatch, student.FirstName));
    }

    private static LinkAttempt FindAttempt(AppUser user, Student? candidate, string lastName, DateOnly dateOfBirth, LinkResult result, string? firstName = null) => new()
    {
        User = user,
        Step = LinkStep.FindRecord,
        EnteredFirstName = firstName ?? candidate?.FirstName,
        EnteredLastName = lastName,
        EnteredDateOfBirth = dateOfBirth,
        EnteredEmail = user.Email,
        CandidateStudent = candidate,
        Result = result,
    };

    private LinkAttempt VerifyAttempt(AppUser user, Student candidate, LinkResult result, int failedSetCount) => new()
    {
        User = user,
        Step = LinkStep.VerifyIdentity,
        CandidateStudent = candidate,
        QuestionCodesAsked = QuestionSet(),
        Result = result,
        FailedSetCount = failedSetCount,
    };

    /// <summary>Three question codes with at least one school history question (03-business-rules.md section 1.3).</summary>
    private string QuestionSet()
    {
        var schoolQuestion = _faker.PickRandom(SchoolHistoryQuestions);
        var others = _faker.Random.Shuffle(AllQuestions.Where(q => q != schoolQuestion)).Take(2);
        return string.Join(',', others.Prepend(schoolQuestion));
    }

    /// <summary>Drops one inner letter, so the name never matches the record.</summary>
    private string Misspell(string name) =>
        name.Length > 3 ? name.Remove(_faker.Random.Int(1, name.Length - 2), 1) : name + "e";
}
