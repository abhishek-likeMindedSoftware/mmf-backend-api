using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Tests.Data;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Infrastructure.Seeding;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Seeding;

/// <summary>The demo data seed on SQLite: the flag, the guards, the volumes and the personas (06-seed-data.md).</summary>
public sealed class DatabaseSeederTests : IDisposable
{
    private readonly SqliteTestDb _db = new();

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Loads_the_demo_data_once()
    {
        (await SeedAsync(SeedTestHost.Settings())).Should().Be(SeedOutcome.Seeded);
        (await SeedAsync(SeedTestHost.Settings())).Should().Be(SeedOutcome.AlreadySeeded);

        await using var db = _db.NewContext();
        (await db.Institutions.CountAsync()).Should().Be(28);
        (await db.Terms.SingleAsync()).Code.Should().Be("FA2027");
        (await db.HighSchools.CountAsync()).Should().Be(8);
        (await db.InterestAreas.CountAsync()).Should().Be(8);
        (await db.ProgramSettings.CountAsync()).Should().Be(1);
        (await db.AppRoles.CountAsync()).Should().Be(7);
        (await db.ContentBlocks.CountAsync()).Should().Be(8);
        (await db.ContentBlocks.Where(b => b.Key == ContentBlockKeys.ClaimNextSteps).OrderBy(b => b.Version).Select(b => b.Status).ToListAsync())
            .Should().Equal(PublishStatus.Retired, PublishStatus.Published);
        (await db.IdentityQuestions.Select(q => q.SourceField).ToListAsync())
            .Should().BeEquivalentTo(IdentityQuestionSources.DistractorRuleBySource.Keys);
        (await db.IdentityQuestions.ToListAsync())
            .Should().OnlyContain(q => IdentityQuestionSources.DistractorRuleBySource[q.SourceField] == q.DistractorRule);
        (await db.AcknowledgmentTemplates.CountAsync()).Should().Be(3);
        (await db.ConsentTemplates.CountAsync()).Should().Be(2);
        (await db.EmailTemplates.Where(e => e.Status == PublishStatus.Published).CountAsync()).Should().Be(10);
        (await db.IdentityQuestions.CountAsync(q => q.IsSchoolHistory)).Should().Be(3);
        (await db.IdentityQuestions.CountAsync()).Should().Be(6);
        (await db.TaskTemplates.CountAsync()).Should().Be(10);
        (await db.LookupValues.Select(l => l.LookupCategoryId).Distinct().CountAsync()).Should().Be(10);
        var categories = await db.LookupCategories.ToListAsync();
        categories.Select(c => c.Code).Should().BeEquivalentTo(await db.LookupValues.Select(l => l.LookupCategory.Code).Distinct().ToListAsync());
        (await db.LookupValues.CountAsync(l => l.LookupCategory.Code == LookupCategories.Language)).Should().Be(5);
        categories.Where(c => c.IsSystem).Select(c => c.Code).Should().BeEquivalentTo(
            [LookupCategories.Priority, LookupCategories.Relationship, LookupCategories.Language, LookupCategories.WithdrawReason, LookupCategories.CorrectionReason]);
        categories.Single(c => c.Code == LookupCategories.UmlOrientation).Name.Should().Be("UMass Lowell orientation dates");
        categories.Should().OnlyContain(c => c.IsActive);

        // Profile templates (B7a, plus the B7b question types): 17 student record questions, 10 others, 13 of the newer types and
        // the 4 claim form questions.
        (await db.ProfileQuestions.CountAsync()).Should().Be(44);
        (await SectionKeysAsync(db, "identity")).Should().Equal("first_name", "middle_name", "last_name", "preferred_name", "date_of_birth");
        (await SectionKeysAsync(db, "school")).Should().Equal("high_school", "graduation_year", "sasid");
        (await SectionKeysAsync(db, "contact")).Should().Equal(ContactKeys);
        (await db.ProfileSections.CountAsync()).Should().Be(10);
        (await db.ProfileTemplates.CountAsync(t => t.Status == PublishStatus.Published)).Should().Be(4);
        (await db.ProfileTemplates.CountAsync(t => t.Status == PublishStatus.Draft)).Should().Be(1);
        (await db.ProfileAnswers.CountAsync()).Should().Be(9);

        var programsPerCollege = await db.Programs.GroupBy(p => p.InstitutionId).Select(g => g.Count()).ToListAsync();
        programsPerCollege.Should().HaveCount(28).And.OnlyContain(n => n >= 6 && n <= 12);
        var salemState = await db.Programs.Where(p => p.Institution.Code == "SSU").ToListAsync();
        salemState.Select(p => p.Code).Should().BeEquivalentTo(["BIO-BS", "BUS-BS", "PSY-BA", "CS-BS", "EDU-BS", "ART-BFA", "NUR-BSN"]);
        salemState.Single(p => p.Code == "NUR-BSN").DirectAdmissionEligible.Should().BeFalse();

        // The term dates are Eastern Time in the CSV and UTC in the database: May 1, 2027, 11:59 PM EDT is 03:59 UTC on May 2.
        (await db.Terms.SingleAsync()).ClaimDeadlineAt.Should().Be(new DateTime(2027, 5, 2, 3, 59, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task Creates_the_class_of_2027_with_the_target_volumes()
    {
        (await SeedAsync(SeedTestHost.Settings())).Should().Be(SeedOutcome.Seeded);

        await using var db = _db.NewContext();
        (await db.Students.CountAsync()).Should().Be(StudentSeed.TotalStudents);
        (await db.Students.CountAsync(s => s.LinkStatus == LinkStatus.LinkedByVerification || s.LinkStatus == LinkStatus.LinkedByDhe))
            .Should().Be(StudentSeed.LinkedStudents);
        (await db.Students.CountAsync(s => s.UserId != null)).Should().Be(StudentSeed.LinkedStudents);
        (await db.Students.CountAsync(s => s.LinkStatus == LinkStatus.Locked)).Should().Be(StudentSeed.LockedStudents);
        (await db.Students.CountAsync(s => s.LinkStatus == LinkStatus.NotLinked)).Should().Be(StudentSeed.NotLinkedStudents);
        (await db.StudentPreferences.CountAsync()).Should().Be(StudentSeed.LinkedStudents);
        (await db.Students.CountAsync(s => s.GraduationYear != 2027)).Should().Be(0);

        // Accounts whose searches found nothing and that are still not linked (DHE linked the others by hand).
        var unmatched = await db.AppUsers
            .Where(u => db.LinkAttempts.Any(a => a.UserId == u.Id && a.Result == LinkResult.NoMatch))
            .Where(u => !db.Students.Any(s => s.UserId == u.Id))
            .CountAsync();
        unmatched.Should().Be(StudentSeed.UnmatchedAccounts);

        // Students: 310 linked, 6 locked, 14 unmatched and Jordan. Staff: 5 personas, 6 generated, 28 college accounts. Plus Ana.
        (await db.AppUserRoles.CountAsync(r => r.Role.Name == RoleConstants.Student)).Should().Be(310 + 6 + 14 + 1);
        (await db.AppUserRoles.CountAsync(r => r.Role.Name == RoleConstants.InstitutionUser)).Should().Be(28 + 1);
        (await db.AppUserRoles.CountAsync(r => r.Role.Name == RoleConstants.Guardian)).Should().Be(1);
        (await db.AppUsers.CountAsync(u => u.EmailVerifiedAt == null)).Should().Be(0);

        // Identity answers are never stored: a verify attempt holds question codes only.
        var codes = await db.LinkAttempts.Where(a => a.Step == LinkStep.VerifyIdentity).Select(a => a.QuestionCodesAsked!).ToListAsync();
        codes.Should().OnlyContain(c => c.Split(',', StringSplitOptions.None).Length == 3);

        // Every row is audited as the system, with the seed reason.
        (await db.AuditLogs.CountAsync()).Should().BeGreaterThan(StudentSeed.TotalStudents);
        (await db.AuditLogs.CountAsync(a => a.Reason != DatabaseSeeder.AuditReason)).Should().Be(0);
    }

    [Fact]
    public async Task Generated_students_are_records_with_contact_details_and_no_account_by_default()
    {
        (await SeedAsync(SeedTestHost.Settings(generatedStudentAccounts: false))).Should().Be(SeedOutcome.Seeded);

        await using var db = _db.NewContext();
        (await db.Students.CountAsync()).Should().Be(StudentSeed.TotalStudents);

        // Only Maya, Jordan and Lin have accounts; Maya is the one linked student.
        (await db.AppUserRoles.CountAsync(r => r.Role.Name == RoleConstants.Student)).Should().Be(StudentSeed.PersonaStudents);
        (await db.Students.CountAsync(s => s.UserId != null)).Should().Be(1);
        (await db.Students.CountAsync(s => s.LinkStatus == LinkStatus.LinkedByVerification)).Should().Be(1);
        (await db.Students.CountAsync(s => s.LinkStatus == LinkStatus.Locked)).Should().Be(1);
        (await db.LinkAttempts.Where(a => a.User.Email != "maya.santos@example.org" && a.User.Email != "lin.chen@example.org").CountAsync()).Should().Be(0);
        (await db.StudentPreferences.CountAsync()).Should().Be(1);

        // Everyone else can be invited: an email (unique, so it can become their account) and, for most, a phone.
        var generated = await db.Students.Where(s => s.UserId == null && s.LinkStatus == LinkStatus.NotLinked && s.Email != null).Select(s => s.Email!).ToListAsync();
        generated.Should().HaveCount(StudentSeed.TotalStudents - StudentSeed.PersonaStudents);
        generated.Should().OnlyHaveUniqueItems();
        (await db.Students.CountAsync(s => s.UserId == null && s.MobilePhone != null)).Should().BeGreaterThan(200);
    }

    [Fact]
    public async Task Seeds_the_personas_with_the_demo_password()
    {
        (await SeedAsync(SeedTestHost.Settings())).Should().Be(SeedOutcome.Seeded);

        await using var db = _db.NewContext();
        foreach (var persona in DemoPersonas.All)
        {
            var user = await db.AppUsers.Include(u => u.UserRoles).ThenInclude(r => r.Role).SingleAsync(u => u.Email == persona.Email);
            user.UserRoles.Select(r => r.Role.Name).Should().Equal(persona.Role);
            SeedTestHost.Hasher.VerifyHashedPassword(user, user.PasswordHash, SeedTestHost.DemoPassword)
                .Should().NotBe(PasswordVerificationResult.Failed, persona.Key);
        }

        var generated = await db.AppUsers.FirstAsync(u => u.Email == "admissions.salem-state@example.org");
        SeedTestHost.Hasher.VerifyHashedPassword(generated, generated.PasswordHash, SeedTestHost.DemoPassword)
            .Should().Be(PasswordVerificationResult.Failed);

        var dana = await db.AppUsers.Include(u => u.Institution).SingleAsync(u => u.Email == "dana.kim@example.org");
        dana.Institution!.Code.Should().Be("SSU");

        var maya = await db.Students.Include(s => s.HighSchool).Include(s => s.Preference!).ThenInclude(p => p.InterestAreas)
            .SingleAsync(s => s.Sasid == StudentSeed.MayaSasid);
        maya.LinkStatus.Should().Be(LinkStatus.LinkedByVerification);
        maya.DateOfBirth.Should().Be(new DateOnly(2009, 6, 2));
        maya.HighSchool.Name.Should().Be("Lawrence High School");
        maya.Email.Should().Be("maya.santos@example.org");
        maya.Preference!.Priority1Code.Should().Be("Cost");
        maya.Preference.Priority2Code.Should().Be("Housing");
        maya.Preference.HousingInterest.Should().Be(HousingInterest.OnCampus);
        maya.Preference.OnboardingCompletedAt.Should().NotBeNull();
        maya.Preference.InterestAreas.Select(a => a.Code).Should().Equal("STEM");

        var access = await db.GuardianAccesses.Include(a => a.Guardian!).ThenInclude(g => g.User).SingleAsync();
        access.StudentId.Should().Be(maya.Id);
        access.Status.Should().Be(GuardianAccessStatus.Active);
        access.RelationshipCode.Should().Be("Mother");
        (access.CanSeeOffers && access.CanSeeClaimStatus && access.CanGetReminders).Should().BeTrue();
        access.Guardian!.User!.Email.Should().Be("ana.santos@example.org");

        var jordan = await db.Students.Include(s => s.HighSchool).SingleAsync(s => s.Sasid == StudentSeed.JordanSasid);
        jordan.LinkStatus.Should().Be(LinkStatus.NotLinked);
        jordan.UserId.Should().BeNull();
        jordan.HighSchool.Name.Should().Be("Brockton High School");
        jordan.AddressLine1.Should().Be("45 Sample Ave");
        jordan.City.Should().Be("Brockton");
        jordan.PostalCode.Should().Be("02301");

        var lin = await db.Students.SingleAsync(s => s.Sasid == StudentSeed.LinSasid);
        lin.LinkStatus.Should().Be(LinkStatus.Locked);
        var linAttempts = await db.LinkAttempts.Where(a => a.User.Email == "lin.chen@example.org").ToListAsync();
        linAttempts.Count(a => a.Step == LinkStep.FindRecord && a.Result == LinkResult.Matched).Should().Be(1);
        linAttempts.Where(a => a.Step == LinkStep.VerifyIdentity).Select(a => (a.Result, a.FailedSetCount))
            .Should().BeEquivalentTo([(LinkResult.Failed, 1), (LinkResult.Failed, 2), (LinkResult.Locked, 3)]);
        linAttempts.Should().OnlyContain(a => a.CandidateStudentId == lin.Id);
    }

    [Fact]
    public async Task Produces_the_same_people_on_every_run()
    {
        (await SeedAsync(SeedTestHost.Settings())).Should().Be(SeedOutcome.Seeded);
        using var other = new SqliteTestDb();
        await using (var otherContext = other.NewContext())
        {
            (await SeedTestHost.Seeder(otherContext, other.AuditContext, other.Clock, SeedTestHost.Settings()).SeedAsync())
                .Should().Be(SeedOutcome.Seeded);
        }

        await using var first = _db.NewContext();
        await using var second = other.NewContext();
        var firstPeople = await first.Students.OrderBy(s => s.Sasid).Select(s => new { s.Sasid, s.FirstName, s.LastName, s.DateOfBirth, s.LinkStatus }).ToListAsync();
        var secondPeople = await second.Students.OrderBy(s => s.Sasid).Select(s => new { s.Sasid, s.FirstName, s.LastName, s.DateOfBirth, s.LinkStatus }).ToListAsync();
        secondPeople.Should().Equal(firstPeople);
    }

    [Fact]
    public async Task Gives_every_persona_the_current_demo_password_on_a_seeded_database()
    {
        (await SeedAsync(SeedTestHost.Settings())).Should().Be(SeedOutcome.Seeded);
        await using (var db = _db.NewContext())
        {
            var luis = await db.AppUsers.SingleAsync(u => u.Email == "luis.ortega@example.org");
            luis.FailedLoginCount = 4;
            luis.LockoutEndAt = _db.Clock.UtcNow.AddMinutes(10);
            await db.SaveChangesAsync();
        }

        const string changed = "Another-demo-pass-9";
        (await SeedAsync(SeedTestHost.Settings(demoPassword: changed))).Should().Be(SeedOutcome.Seeded);

        await using var check = _db.NewContext();
        var personaEmails = DemoPersonas.All.Select(p => p.Email).Distinct().ToList();
        var personas = await check.AppUsers.Where(u => personaEmails.Contains(u.Email)).ToListAsync();
        personas.Should().HaveCount(personaEmails.Count);
        personas.Should().OnlyContain(u =>
            SeedTestHost.Hasher.VerifyHashedPassword(u, u.PasswordHash, changed) != PasswordVerificationResult.Failed);
        var repaired = personas.Single(u => u.Email == "luis.ortega@example.org");
        repaired.FailedLoginCount.Should().Be(0);
        repaired.LockoutEndAt.Should().BeNull();

        // Nothing left to change: the next run with the same password is a no-op.
        (await SeedAsync(SeedTestHost.Settings(demoPassword: changed))).Should().Be(SeedOutcome.AlreadySeeded);
    }

    [Fact]
    public async Task Gives_claim_next_steps_its_version_history_on_a_database_seeded_before_it_had_one()
    {
        (await SeedAsync(SeedTestHost.Settings())).Should().Be(SeedOutcome.Seeded);

        // An older seed had only a Published version 1 (soft delete, so the repair sees only the live versions).
        await using (var db = _db.NewContext())
        {
            var blocks = await db.ContentBlocks.Where(b => b.Key == ContentBlockKeys.ClaimNextSteps).OrderBy(b => b.Version).ToListAsync();
            db.ContentBlocks.Remove(blocks[1]);
            await db.SaveChangesAsync();
            blocks[0].Status = PublishStatus.Published;
            await db.SaveChangesAsync();
        }

        (await SeedAsync(SeedTestHost.Settings())).Should().Be(SeedOutcome.Seeded);

        await using (var check = _db.NewContext())
        {
            var versions = await check.ContentBlocks.Where(b => b.Key == ContentBlockKeys.ClaimNextSteps).OrderBy(b => b.Version).ToListAsync();
            versions.Select(b => (b.Version, b.Status)).Should().Equal((1, PublishStatus.Retired), (2, PublishStatus.Published));
            versions[1].BodyMarkdown.Should().Contain("{{institution}}").And.Contain("checklist");
        }

        // Done once: the next run changes nothing.
        (await SeedAsync(SeedTestHost.Settings())).Should().Be(SeedOutcome.AlreadySeeded);
    }

    [Fact]
    public async Task Gives_student_profile_every_student_record_question_on_a_database_seeded_before_it_had_them()
    {
        (await SeedAsync(SeedTestHost.Settings())).Should().Be(SeedOutcome.Seeded);

        // An older seed had only first_name, last_name, date_of_birth, high_school, graduation_year, email and mobile_phone.
        string[] later = ["middle_name", "preferred_name", "sasid", "address_line1", "address_line2", "city", "state", "postal_code", "sms_opt_in", "student_preferred_language"];
        await using (var db = _db.NewContext())
        {
            db.ProfileSectionQuestions.RemoveRange(await db.ProfileSectionQuestions.Where(l => later.Contains(l.Question.QuestionKey)).ToListAsync());
            db.ProfileQuestions.RemoveRange(await db.ProfileQuestions.Where(q => later.Contains(q.QuestionKey)).ToListAsync());
            var firstName = await db.ProfileQuestions.SingleAsync(q => q.QuestionKey == "first_name");
            firstName.Label = "First name";
            firstName.HelpText = null;
            await db.SaveChangesAsync();
        }

        (await SeedAsync(SeedTestHost.Settings())).Should().Be(SeedOutcome.Seeded);

        await using (var check = _db.NewContext())
        {
            (await SectionKeysAsync(check, "identity")).Should().Equal("first_name", "middle_name", "last_name", "preferred_name", "date_of_birth");
            (await SectionKeysAsync(check, "school")).Should().Equal("high_school", "graduation_year", "sasid");
            (await SectionKeysAsync(check, "contact")).Should().Equal(ContactKeys);

            var firstName = await check.ProfileQuestions.SingleAsync(q => q.QuestionKey == "first_name");
            firstName.Label.Should().Be("Legal first name");
            firstName.HelpText.Should().Be("Your legal name comes from your school record.");
            (await check.ProfileQuestions.Where(q => later.Contains(q.QuestionKey)).ToListAsync())
                .Should().HaveCount(later.Length).And.OnlyContain(q => q.BoundFieldPolicyId != null);
            (await check.ProfileSectionQuestions.SingleAsync(l => l.Question.QuestionKey == "address_line1")).IsRequired.Should().BeTrue();
        }

        // Done once: the next run changes nothing, so later console edits stay.
        (await SeedAsync(SeedTestHost.Settings())).Should().Be(SeedOutcome.AlreadySeeded);
    }

    private static readonly string[] ContactKeys =
        ["address_line1", "address_line2", "city", "state", "postal_code", "email", "mobile_phone", "sms_opt_in", "student_preferred_language"];

    private static Task<List<string>> SectionKeysAsync(MyMassFutureDbContext db, string sectionKey) =>
        db.ProfileSectionQuestions.Where(l => l.Section.SectionKey == sectionKey).OrderBy(l => l.SortOrder).Select(l => l.Question.QuestionKey).ToListAsync();

    [Fact]
    public async Task Recreates_a_missing_console_persona_with_its_role()
    {
        (await SeedAsync(SeedTestHost.Settings())).Should().Be(SeedOutcome.Seeded);
        await using (var db = _db.NewContext())
        {
            db.AppUsers.Remove(await db.AppUsers.SingleAsync(u => u.Email == "superadmin@example.org"));
            await db.SaveChangesAsync();
        }

        (await SeedAsync(SeedTestHost.Settings())).Should().Be(SeedOutcome.Seeded);

        await using var check = _db.NewContext();
        var superAdmin = await check.AppUsers.Include(u => u.UserRoles).ThenInclude(r => r.Role)
            .SingleAsync(u => u.Email == "superadmin@example.org");
        superAdmin.UserRoles.Select(r => r.Role.Name).Should().Equal(RoleConstants.SuperAdministrator);
        superAdmin.IsActive.Should().BeTrue();
        superAdmin.EmailVerifiedAt.Should().NotBeNull();
        SeedTestHost.Hasher.VerifyHashedPassword(superAdmin, superAdmin.PasswordHash, SeedTestHost.DemoPassword)
            .Should().NotBe(PasswordVerificationResult.Failed);
    }

    [Fact]
    public async Task Refuses_a_weak_demo_password_on_a_seeded_database_and_changes_nothing()
    {
        (await SeedAsync(SeedTestHost.Settings())).Should().Be(SeedOutcome.Seeded);
        (await SeedAsync(SeedTestHost.Settings(demoPassword: "Short-1"))).Should().Be(SeedOutcome.InvalidDemoPassword);

        await using var check = _db.NewContext();
        var erin = await check.AppUsers.SingleAsync(u => u.Email == "erin.walsh@example.org");
        SeedTestHost.Hasher.VerifyHashedPassword(erin, erin.PasswordHash, SeedTestHost.DemoPassword)
            .Should().NotBe(PasswordVerificationResult.Failed);
    }

    [Fact]
    public async Task Does_nothing_when_the_flag_is_off()
    {
        (await SeedAsync(SeedTestHost.Settings(enabled: false))).Should().Be(SeedOutcome.Disabled);
        await AssertEmptyAsync();
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task Never_loads_demo_data_outside_Development_and_Demo(string environment)
    {
        await using (var db = _db.NewContext())
        {
            (await SeedTestHost.Seeder(db, _db.AuditContext, _db.Clock, SeedTestHost.Settings(), environment).SeedAsync())
                .Should().Be(SeedOutcome.NotAllowedInEnvironment);
        }

        await AssertEmptyAsync();
    }

    [Fact]
    public async Task Runs_in_the_Demo_environment()
    {
        await using var db = _db.NewContext();
        (await SeedTestHost.Seeder(db, _db.AuditContext, _db.Clock, SeedTestHost.Settings(), "Demo").SeedAsync())
            .Should().Be(SeedOutcome.Seeded);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Short-1")]
    [InlineData("no-digits-in-this-one")]
    public async Task Refuses_a_missing_or_weak_demo_password(string? password)
    {
        (await SeedAsync(SeedTestHost.Settings(demoPassword: password))).Should().Be(SeedOutcome.InvalidDemoPassword);
        await AssertEmptyAsync();
    }

    [Fact]
    public async Task Refuses_a_data_folder_without_the_seed_files()
    {
        var empty = Directory.CreateTempSubdirectory("mmf-seed-").FullName;
        try
        {
            (await SeedAsync(SeedTestHost.Settings(dataDirectory: empty))).Should().Be(SeedOutcome.DataNotFound);
            await AssertEmptyAsync();
        }
        finally
        {
            Directory.Delete(empty);
        }
    }

    private async Task<SeedOutcome> SeedAsync(SeedSettings settings)
    {
        await using var db = _db.NewContext();
        return await SeedTestHost.Seeder(db, _db.AuditContext, _db.Clock, settings).SeedAsync();
    }

    private async Task AssertEmptyAsync()
    {
        await using var db = _db.NewContext();
        (await db.Institutions.AnyAsync()).Should().BeFalse();
        (await db.AppUsers.AnyAsync()).Should().BeFalse();
        (await db.Students.AnyAsync()).Should().BeFalse();
    }
}
