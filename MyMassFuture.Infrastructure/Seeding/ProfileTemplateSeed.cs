using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Common;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>
/// Step 4 of the seed (B7a; adds the rows, the caller saves): the profile templates of STUDENT_GUARDIAN_PORTAL_PLAN.md
/// section 10.6, the same as the console mock (<c>FrontendConsole/src/mocks/fixtures/profiles.ts</c>): <c>student_profile</c>
/// v1 and a Draft v2 that adds career plans and (B7b) household and plans, one question of each newer type, <c>guardian_details</c> v1 and <c>umass_lowell_claim</c> v1, their sections,
/// questions and choice lists, and a few of Maya's answers so the preview has values.
/// </summary>
internal static class ProfileTemplateSeed
{
    public const string PublishedBy = "erin.walsh@example.org";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Ranked by <c>college_priorities</c>; short codes, as in the console mock.</summary>
    private static readonly (string Code, string Label)[] CollegePriorities =
    [
        ("COST", "Cost"), ("DISTANCE", "Distance from home"), ("PROGRAMS", "Programs offered"), ("HOUSING", "Housing"), ("SIZE", "Campus size"),
    ];

    private static readonly (string Category, string[] Labels)[] ChoiceLists =
    [
        (LookupCategories.SupportNeeds, ["Tutoring", "Disability services", "Counseling", "Help with financial aid", "Child care"]),
        (LookupCategories.ContactTime, ["Morning", "Afternoon", "Evening"]),
        (LookupCategories.InterestArea, ["Business", "Health", "STEM", "Education", "Arts", "Trades and technology", "Undecided"]),
        (LookupCategories.UmlOrientation, ["June 12", "June 26", "July 10"]),
    ];

    public static async Task AddAsync(MyMassFutureDbContext db, DateTime now, CancellationToken cancellationToken)
    {
        // The lists were added in step 1; each value points at its list by id.
        var lists = await db.LookupCategories.ToDictionaryAsync(c => c.Code, StringComparer.Ordinal, cancellationToken);
        db.LookupValues.AddRange(ChoiceLists.SelectMany(list => list.Labels.Select((label, i) =>
            new LookupValue { LookupCategory = lists[list.Category], Code = ChoiceCode(label), Label = label, SortOrder = i + 1 })));
        db.LookupValues.AddRange(CollegePriorities.Select((choice, i) =>
            new LookupValue { LookupCategory = lists[LookupCategories.CollegePriority], Code = choice.Code, Label = choice.Label, SortOrder = i + 1 }));

        var policies = await db.FieldPolicies.Where(p => p.EntityName == nameof(Student)).ToListAsync(cancellationToken);
        FieldPolicy? Policy(string field) => policies.FirstOrDefault(p => p.FieldName == field);
        var lowell = await db.Institutions.SingleAsync(i => i.Code == "UML", cancellationToken);

        ProfileQuestion Question(string key, string label, ProfileFieldType type, string? category = null, FieldPolicy? bound = null,
            bool delivered = true, string? help = null, ProfileQuestionConfig? config = null) => new()
        {
            Id = Guid.NewGuid(),
            QuestionKey = key,
            Label = label,
            FieldType = type,
            ChoiceCategory = category,
            BoundFieldPolicy = bound,
            IncludeInDelivery = delivered,
            HelpText = help,
            ConfigJson = config is null ? null : JsonSerializer.Serialize(config, Json),
        };

        var firstName = Question("first_name", "First name", ProfileFieldType.ShortText, bound: Policy(nameof(Student.FirstName)));
        var middleName = Question("middle_name", "Middle name", ProfileFieldType.ShortText, bound: Policy(nameof(Student.MiddleName)));
        var lastName = Question("last_name", "Last name", ProfileFieldType.ShortText, bound: Policy(nameof(Student.LastName)));
        var suffix = Question("suffix", "Suffix", ProfileFieldType.ShortText, bound: Policy(nameof(Student.Suffix)));
        var preferredName = Question("preferred_name", "Preferred name", ProfileFieldType.ShortText, bound: Policy(nameof(Student.PreferredName)));
        var sasid = Question("sasid", "SASID", ProfileFieldType.ShortText, bound: Policy(nameof(Student.Sasid)));
        var addressLine1 = Question("address_line1", "Street address", ProfileFieldType.ShortText, bound: Policy(nameof(Student.AddressLine1)));
        var addressLine2 = Question("address_line2", "Apartment or unit", ProfileFieldType.ShortText, bound: Policy(nameof(Student.AddressLine2)));
        var city = Question("city", "City or town", ProfileFieldType.ShortText, bound: Policy(nameof(Student.City)));
        var state = Question("state", "State", ProfileFieldType.ShortText, bound: Policy(nameof(Student.State)));
        var postalCode = Question("postal_code", "ZIP code", ProfileFieldType.ShortText, bound: Policy(nameof(Student.PostalCode)));
        var smsOptIn = Question("sms_opt_in", "Text message reminders", ProfileFieldType.Toggle, bound: Policy(nameof(Student.SmsOptIn)));
        var studentLanguage = Question("student_preferred_language", "Preferred language", ProfileFieldType.ShortText,
            bound: Policy(nameof(Student.PreferredLanguage)), delivered: false);
        var birthDate = Question("date_of_birth", "Date of birth", ProfileFieldType.Date, bound: Policy(nameof(Student.DateOfBirth)));
        var highSchool = Question("high_school", "High school", ProfileFieldType.ShortText, bound: Policy(nameof(Student.HighSchool)));
        var gradYear = Question("graduation_year", "Graduation year", ProfileFieldType.Number, bound: Policy(nameof(Student.GraduationYear)));
        var email = Question("email", "Email", ProfileFieldType.Email, bound: Policy(nameof(Student.Email)));
        var mobile = Question("mobile_phone", "Mobile phone", ProfileFieldType.Phone, bound: Policy(nameof(Student.MobilePhone)));
        var firstGen = Question("first_generation", "Will you be the first in your family to go to college?", ProfileFieldType.YesNo);
        var hasSiblings = Question("has_siblings_in_college", "Do you have brothers or sisters in college now?", ProfileFieldType.YesNo);
        var siblingCollege = Question("sibling_college", "Which college?", ProfileFieldType.ShortText, config: new ProfileQuestionConfig { MaxLength = 100 });
        var support = Question("support_needs", "What support would help you in college?", ProfileFieldType.MultiChoice,
            LookupCategories.SupportNeeds, help: "Optional. Choose any that apply.");
        var career = Question("career_interest", "Which career area interests you most?", ProfileFieldType.SingleChoice, LookupCategories.InterestArea);
        var contactTime = Question("preferred_contact_time", "When is the best time to reach you?", ProfileFieldType.SingleChoice,
            LookupCategories.ContactTime, delivered: false);
        var language = Question("preferred_language", "Which language do you prefer?", ProfileFieldType.SingleChoice, LookupCategories.Language, delivered: false);
        var orientation = Question("uml_orientation_session", "Which orientation session will you attend?", ProfileFieldType.SingleChoice,
            LookupCategories.UmlOrientation);
        var honors = Question("uml_honors_interest", "Are you interested in the Honors College?", ProfileFieldType.YesNo);
        var transcript = Question("final_transcript", "Upload your final transcript", ProfileFieldType.File,
            config: new ProfileQuestionConfig { AcceptedFileTypes = ["pdf"] });
        db.ProfileQuestions.AddRange(middleName, suffix, preferredName, sasid, addressLine1, addressLine2, city, state, postalCode, smsOptIn,
            studentLanguage, firstName, lastName, birthDate, highSchool, gradYear, email, mobile, firstGen, hasSiblings, siblingCollege,
            support, career, contactTime, language, orientation, honors, transcript);

        // B7b: one question of each newer type, in the Draft v2 only (the same keys as the console mock).
        var homeAddress = Question("home_address", "Home address", ProfileFieldType.Address);
        var householdSize = Question("household_size", "How many people live in your household?", ProfileFieldType.Number,
            config: new ProfileQuestionConfig { Min = 1, Max = 20 });
        var householdIncome = Question("household_income", "Household income (estimate)", ProfileFieldType.Currency,
            config: new ProfileQuestionConfig { Min = 0, Max = 1_000_000 });
        var incomePerPerson = Question("income_per_person", "Income per person (estimate)", ProfileFieldType.Calculation,
            config: new ProfileQuestionConfig { Expression = "if({household_size} > 0, {household_income} / {household_size}, null)", ResultType = "currency" });
        var gpa = Question("high_school_gpa", "High school GPA", ProfileFieldType.Decimal, config: new ProfileQuestionConfig { Min = 0, Max = 5, Decimals = 2 });
        var startYear = Question("expected_start_year", "Year you plan to start college", ProfileFieldType.Year,
            config: new ProfileQuestionConfig { Min = 2027, Max = 2030 });
        var textUpdates = Question("wants_text_updates", "Send me text message updates", ProfileFieldType.Toggle);
        var priorities = Question("college_priorities", "Rank what matters most when choosing a college", ProfileFieldType.Ranking,
            LookupCategories.CollegePriority, config: new ProfileQuestionConfig { MaxItems = 3 });
        var availability = Question("weekly_availability", "When are you available for orientation events?", ProfileFieldType.Matrix,
            config: new ProfileQuestionConfig
            {
                Rows = [new("weekdays", "Weekdays"), new("weekends", "Weekends")],
                Columns = [new("morning", "Morning"), new("afternoon", "Afternoon"), new("evening", "Evening")],
                MultiplePerRow = true,
            });
        var firstGenConfirm = Question("first_generation_confirm", "First in your family to go to college? (the same answer as before)",
            ProfileFieldType.Reference, config: new ProfileQuestionConfig { ReferenceKey = firstGen.QuestionKey });
        var highSchoolDisplay = Question("high_school_display", "Your high school", ProfileFieldType.Display,
            config: new ProfileQuestionConfig { Source = ProfileFacts.StudentHighSchool });
        var outreachNotes = Question("dhe_outreach_notes", "Outreach notes (DHE only)", ProfileFieldType.Hidden, delivered: false);
        var signature = Question("profile_signature", "Type your full name to sign", ProfileFieldType.Signature,
            config: new ProfileQuestionConfig { Statement = "I confirm the information in my profile is true and complete." });
        db.ProfileQuestions.AddRange(homeAddress, householdSize, householdIncome, incomePerPerson, gpa, startYear, textUpdates, priorities,
            availability, firstGenConfirm, highSchoolDisplay, outreachNotes, signature);

        static ProfileSection Section(string key, string title, int sortOrder, params (ProfileQuestion Question, bool Required)[] questions)
        {
            var section = new ProfileSection { Id = Guid.NewGuid(), SectionKey = key, Title = title, SortOrder = sortOrder };
            for (var i = 0; i < questions.Length; i++)
            {
                section.Questions.Add(new ProfileSectionQuestion { Question = questions[i].Question, IsRequired = questions[i].Required, SortOrder = i + 1 });
            }

            return section;
        }

        var identity = Section("identity", "Identity", 1, (firstName, true), (middleName, false), (lastName, true), (suffix, false),
            (preferredName, false), (birthDate, true));
        identity.Description = "From your school record. Ask for a correction if something is wrong.";
        var school = Section("school", "School", 2, (highSchool, true), (gradYear, true), (sasid, false));
        var contact = Section("contact", "Contact", 3, (addressLine1, false), (addressLine2, false), (city, false), (state, false),
            (postalCode, false), (email, true), (mobile, false), (smsOptIn, false), (studentLanguage, false));
        var about = Section("about_you", "About you", 4, (firstGen, true), (hasSiblings, false), (support, false));
        var siblings = Section("siblings_in_college", "Brothers and sisters in college", 1, (siblingCollege, true));
        siblings.ParentSection = about;
        siblings.IsRepeatable = true;
        siblings.MinEntries = 1;
        siblings.MaxEntries = 6;
        siblings.RulesJson = JsonSerializer.Serialize(
            new ProfileRuleSet(new ProfileConditionGroup("all", [new ProfileCondition("answer:has_siblings_in_college", "isTrue")]), null), Json);
        var careerPlans = Section("career_plans", "Career plans", 5, (career, false));
        var guardianContact = Section("guardian_contact", "How to reach you", 6, (contactTime, true), (language, true));
        var umlQuestions = Section("uml_questions", "Questions from UMass Lowell", 7, (orientation, true), (honors, false));
        var householdAndPlans = Section("household_and_plans", "Household and plans", 6, (homeAddress, true), (householdSize, false),
            (householdIncome, false), (incomePerPerson, false), (gpa, false), (startYear, false), (textUpdates, false), (priorities, false),
            (availability, false), (firstGenConfirm, false), (highSchoolDisplay, false), (outreachNotes, false), (signature, true));
        db.ProfileSections.AddRange(identity, school, contact, about, siblings, careerPlans, guardianContact, umlQuestions, householdAndPlans);

        static ProfileTemplate Template(string code, string name, string description, ProfileTemplatePurpose purpose, ProfileAudience audience,
            int version, PublishStatus status, DateTime? publishedAt, params ProfileSection[] sections)
        {
            var template = new ProfileTemplate
            {
                Id = Guid.NewGuid(),
                Code = code,
                Name = name,
                Description = description,
                Purpose = purpose,
                Audience = audience,
                Version = version,
                Status = status,
                PublishedAt = publishedAt,
                PublishedByUserName = publishedAt is null ? null : PublishedBy,
            };
            for (var i = 0; i < sections.Length; i++)
            {
                template.Sections.Add(new ProfileTemplateSection { Section = sections[i], SortOrder = i + 1 });
            }

            return template;
        }

        var umlClaim = Template("umass_lowell_claim", "UMass Lowell claim questions", "Asked when a student claims a spot at UMass Lowell.",
            ProfileTemplatePurpose.ClaimQuestions, ProfileAudience.Student, 1, PublishStatus.Published, now, umlQuestions);
        umlClaim.Institution = lowell;
        db.ProfileTemplates.AddRange(
            Template("student_profile", "Student profile", "The profile every student confirms. The default for every term.",
                ProfileTemplatePurpose.Profile, ProfileAudience.Student, 1, PublishStatus.Published, now, identity, school, contact, about),
            Template("student_profile", "Student profile", "Adds career plans for Fall 2027.",
                ProfileTemplatePurpose.Profile, ProfileAudience.Student, 2, PublishStatus.Draft, null, identity, school, contact, about, careerPlans,
                householdAndPlans),
            Template("guardian_details", "Guardian details", "What a parent or guardian tells DHE about themselves. Never sent to colleges.",
                ProfileTemplatePurpose.Profile, ProfileAudience.Guardian, 1, PublishStatus.Published, now, guardianContact),
            umlClaim);

        // Maya's answers: first in her family, one brother at UMass Lowell, and tutoring.
        var maya = await db.Students.SingleAsync(s => s.Sasid == StudentSeed.MayaSasid, cancellationToken);
        var entry = new ProfileSectionEntry { Section = siblings, Student = maya, SortOrder = 1 };
        db.ProfileSectionEntries.Add(entry);
        db.ProfileAnswers.AddRange(
            new ProfileAnswer { Question = firstGen, Student = maya, ValueBool = true, AnsweredAt = now },
            new ProfileAnswer { Question = hasSiblings, Student = maya, ValueBool = true, AnsweredAt = now },
            new ProfileAnswer { Question = support, Student = maya, ValueJson = JsonSerializer.Serialize(new[] { ChoiceCode("Tutoring") }), AnsweredAt = now },
            new ProfileAnswer { Question = siblingCollege, Student = maya, SectionEntry = entry, ValueText = "UMass Lowell", AnsweredAt = now },
            new ProfileAnswer { Question = householdSize, Student = maya, ValueNumber = 4, AnsweredAt = now },
            new ProfileAnswer { Question = householdIncome, Student = maya, ValueNumber = 62_000, AnsweredAt = now },
            new ProfileAnswer { Question = startYear, Student = maya, ValueNumber = 2027, AnsweredAt = now },
            new ProfileAnswer { Question = priorities, Student = maya, ValueJson = JsonSerializer.Serialize(new[] { "COST", "PROGRAMS", "HOUSING" }), AnsweredAt = now },
            new ProfileAnswer { Question = textUpdates, Student = maya, ValueBool = true, AnsweredAt = now });
    }

    /// <summary>"Help with financial aid" becomes <c>HELP_WITH_FINANCIAL_AID</c>, as the console mock does.</summary>
    private static string ChoiceCode(string label) =>
        string.Join('_', label.ToUpperInvariant().Split(Separators, StringSplitOptions.RemoveEmptyEntries));

    private static readonly char[] Separators = [' ', '-', '(', ')', ',', '.', '/'];
}
