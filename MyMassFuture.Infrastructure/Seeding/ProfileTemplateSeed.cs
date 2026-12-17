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
/// questions and choice lists, and a few of Maya's answers so the preview has values. Identity, School and Contact hold the student
/// record exactly as the portal Profile page shows it (<see cref="RecordQuestions"/>); <see cref="AddMissingStudentRecordQuestionsAsync"/>
/// brings a database seeded earlier up to that.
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

    private const string IdentitySectionKey = "identity";
    private const string SchoolSectionKey = "school";
    private const string ContactSectionKey = "contact";

    /// <summary>A question bound to a <see cref="Student"/> field through its FieldPolicy.</summary>
    private sealed record RecordQuestion(
        string SectionKey, string Key, string Label, ProfileFieldType Type, string Field, bool Required, string? Help = null, bool Delivered = true);

    /// <summary>
    /// The student record as the portal Profile page shows it (<c>ProfileService</c>, tabs Personal and school, and Contact): the same
    /// fields, order, labels and help. The page shows the address as one line; the template keeps its five fields.
    /// </summary>
    private static readonly RecordQuestion[] RecordQuestions =
    [
        new(IdentitySectionKey, "first_name", "Legal first name", ProfileFieldType.ShortText, nameof(Student.FirstName), true,
            "Your legal name comes from your school record."),
        new(IdentitySectionKey, "middle_name", "Middle name", ProfileFieldType.ShortText, nameof(Student.MiddleName), false),
        new(IdentitySectionKey, "last_name", "Legal last name", ProfileFieldType.ShortText, nameof(Student.LastName), true),
        new(IdentitySectionKey, "preferred_name", "Preferred name", ProfileFieldType.ShortText, nameof(Student.PreferredName), false,
            "We use this in greetings."),
        new(IdentitySectionKey, "date_of_birth", "Date of birth", ProfileFieldType.Date, nameof(Student.DateOfBirth), true),
        new(SchoolSectionKey, "high_school", "High school", ProfileFieldType.ShortText, nameof(Student.HighSchool), true),
        new(SchoolSectionKey, "graduation_year", "Graduation year", ProfileFieldType.Number, nameof(Student.GraduationYear), true),
        new(SchoolSectionKey, "sasid", "SASID", ProfileFieldType.ShortText, nameof(Student.Sasid), false, "Shown with only the last four digits."),
        new(ContactSectionKey, "address_line1", "Street address", ProfileFieldType.ShortText, nameof(Student.AddressLine1), true,
            "A change to your address goes to DHE for review."),
        new(ContactSectionKey, "address_line2", "Apartment or unit", ProfileFieldType.ShortText, nameof(Student.AddressLine2), false),
        new(ContactSectionKey, "city", "City or town", ProfileFieldType.ShortText, nameof(Student.City), true),
        new(ContactSectionKey, "state", "State", ProfileFieldType.ShortText, nameof(Student.State), true),
        new(ContactSectionKey, "postal_code", "ZIP code", ProfileFieldType.ShortText, nameof(Student.PostalCode), true),
        new(ContactSectionKey, "email", "Email", ProfileFieldType.Email, nameof(Student.Email), true, "Colleges use this to reach you."),
        new(ContactSectionKey, "mobile_phone", "Mobile phone", ProfileFieldType.Phone, nameof(Student.MobilePhone), false),
        new(ContactSectionKey, "sms_opt_in", "Text messages", ProfileFieldType.Toggle, nameof(Student.SmsOptIn), false),
        new(ContactSectionKey, "student_preferred_language", "Preferred language", ProfileFieldType.ShortText, nameof(Student.PreferredLanguage), false,
            Delivered: false),
    ];

    private static ProfileQuestion NewRecordQuestion(RecordQuestion spec, FieldPolicy? policy) => new()
    {
        Id = Guid.NewGuid(),
        QuestionKey = spec.Key,
        Label = spec.Label,
        FieldType = spec.Type,
        BoundFieldPolicy = policy,
        IncludeInDelivery = spec.Delivered,
        HelpText = spec.Help,
    };

    /// <summary>
    /// Repair for a database seeded before the Identity, School and Contact sections held the whole student record: when a record
    /// field has no question yet, adds the missing bound questions and gives the record questions of those sections the portal's
    /// labels, help, order and required flags (other questions follow them). It runs only while a field is missing, so later console
    /// edits stay. The sections are shared, so every version of <c>student_profile</c> changes, the Published one included, as a
    /// fresh seed would have made it. True when something changed; the caller saves.
    /// </summary>
    public static async Task<bool> AddMissingStudentRecordQuestionsAsync(MyMassFutureDbContext db, CancellationToken cancellationToken)
    {
        var sectionKeys = RecordQuestions.Select(r => r.SectionKey).Distinct().ToList();
        var sections = await db.ProfileSections
            .Include(s => s.Questions).ThenInclude(l => l.Question)
            .Where(s => sectionKeys.Contains(s.SectionKey))
            .ToDictionaryAsync(s => s.SectionKey, StringComparer.Ordinal, cancellationToken);
        var policies = await db.FieldPolicies
            .Where(p => p.EntityName == nameof(Student))
            .ToDictionaryAsync(p => p.FieldName, StringComparer.Ordinal, cancellationToken);
        if (sections.Count != sectionKeys.Count || RecordQuestions.Any(r => !policies.ContainsKey(r.Field)))
        {
            // Not the seeded templates or field policies: nothing to bring up to date.
            return false;
        }

        var keys = RecordQuestions.Select(r => r.Key).ToList();
        var policyIds = policies.Values.Select(p => p.Id).ToList();
        var questions = await db.ProfileQuestions
            .Where(q => keys.Contains(q.QuestionKey) || (q.BoundFieldPolicyId != null && policyIds.Contains(q.BoundFieldPolicyId.Value)))
            .ToListAsync(cancellationToken);
        ProfileQuestion? Existing(RecordQuestion spec) =>
            questions.FirstOrDefault(q => q.BoundFieldPolicyId == policies[spec.Field].Id) ?? questions.FirstOrDefault(q => q.QuestionKey == spec.Key);

        if (RecordQuestions.All(spec => Existing(spec) is not null))
        {
            return false;
        }

        foreach (var group in RecordQuestions.GroupBy(r => r.SectionKey))
        {
            var section = sections[group.Key];
            var placed = new List<ProfileSectionQuestion>();
            foreach (var spec in group)
            {
                var policy = policies[spec.Field];
                var question = Existing(spec);
                if (question is null)
                {
                    question = NewRecordQuestion(spec, policy);
                    db.ProfileQuestions.Add(question);
                    questions.Add(question);
                }
                else if (question.BoundFieldPolicyId is { } boundId && boundId != policy.Id)
                {
                    // The key belongs to a question bound to another field; leave it alone.
                    continue;
                }
                else
                {
                    question.Label = spec.Label;
                    question.HelpText = spec.Help;
                    question.BoundFieldPolicy = policy;
                }

                var link = section.Questions.FirstOrDefault(l => l.Question == question);
                if (link is null)
                {
                    link = new ProfileSectionQuestion { Id = Guid.NewGuid(), Section = section, Question = question };
                    // Added through the set, not only the tracked section: a new row with its Id already set, found through a
                    // navigation, is tracked as Modified and saved as an UPDATE that matches no row (DbUpdateConcurrencyException).
                    db.ProfileSectionQuestions.Add(link);
                }

                link.IsRequired = spec.Required;
                placed.Add(link);
            }

            // The record questions first in the portal's order, then whatever else the section holds, in its own order.
            var order = placed.Concat(section.Questions.Except(placed).OrderBy(l => l.SortOrder)).ToList();
            for (var i = 0; i < order.Count; i++)
            {
                order[i].SortOrder = i + 1;
            }
        }

        return true;
    }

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

        // The questions bound to the student record, in the portal Profile page's order and wording.
        var recordQuestions = RecordQuestions.ToDictionary(r => r.Key, r => NewRecordQuestion(r, Policy(r.Field)), StringComparer.Ordinal);
        db.ProfileQuestions.AddRange(recordQuestions.Values);
        (ProfileQuestion, bool)[] RecordSection(string sectionKey) =>
            [.. RecordQuestions.Where(r => r.SectionKey == sectionKey).Select(r => (recordQuestions[r.Key], r.Required))];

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
        db.ProfileQuestions.AddRange(firstGen, hasSiblings, siblingCollege, support, career, contactTime, language, orientation, honors, transcript);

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

        var identity = Section(IdentitySectionKey, "Identity", 1, RecordSection(IdentitySectionKey));
        identity.Description = "From your school record. Ask for a correction if something is wrong.";
        var school = Section(SchoolSectionKey, "School", 2, RecordSection(SchoolSectionKey));
        var contact = Section(ContactSectionKey, "Contact", 3, RecordSection(ContactSectionKey));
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
