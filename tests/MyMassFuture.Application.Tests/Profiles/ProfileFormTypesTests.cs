using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Services.Profiles;
using MyMassFuture.Core.Models;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Profiles;

/// <summary>
/// The newer question types in the rendered form, the preview check and publish (profile-question-types.md sections 5
/// to 7), on the seeded Draft student_profile v2 with its "Household and plans" section.
/// </summary>
public sealed class ProfileFormTypesTests : IAsyncLifetime
{
    private const string Reason = "Requested by the program office for Fall 2027.";
    private const string Household = "household_and_plans";

    private readonly ProfileTestHost _host = new();

    public Task InitializeAsync() => _host.SeedAsync();

    public Task DisposeAsync()
    {
        _host.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task The_preview_shows_references_displays_calculations_and_hidden_questions_to_staff()
    {
        var draft = await _host.TemplateIdAsync("student_profile", 2);
        var maya = await MayaIdAsync();

        var result = await _host.Templates(ProfileTestHost.Analyst(), s => s.PreviewAsync(draft, maya, null, default));

        result.Success.Should().BeTrue(result.Message);
        var form = result.Data!;
        form.Facts[ProfileFacts.StudentFullName].Should().Be("Maya Santos");
        form.Facts[ProfileFacts.StudentDateOfBirth].Should().BeOfType<string>().Which.Should().MatchRegex("^\\d{4}-\\d{2}-\\d{2}$");
        form.Facts.Should().NotContainKey(ProfileFacts.GuardianFullName);

        var household = form.Sections.Single(s => s.Key == Household);
        var questions = household.Questions.ToDictionary(q => q.Key);
        questions["income_per_person"].Value.Should().Be(15500d);
        questions["income_per_person"].DisplayValue.Should().Be("$15,500");
        questions["household_income"].DisplayValue.Should().Be("$62,000");
        questions["college_priorities"].DisplayValue.Should().Be("Cost, Programs offered, Housing");
        questions["college_priorities"].Choices!.Select(c => c.Code).Should().Equal("COST", "DISTANCE", "PROGRAMS", "HOUSING", "SIZE");
        questions["wants_text_updates"].Value.Should().Be(true);
        questions["wants_text_updates"].AnsweredAt.Should().NotBeNull();

        var reference = questions["first_generation_confirm"];
        reference.FieldType.Should().Be(ProfileFieldType.YesNo);
        reference.ValueKey.Should().Be("first_generation");
        reference.ReferenceKey.Should().Be("first_generation");
        reference.Value.Should().Be(true);
        reference.Label.Should().StartWith("First in your family");

        var display = questions["high_school_display"];
        display.Value.Should().NotBeNull().And.Be(form.Facts[ProfileFacts.StudentHighSchool]);
        display.DisplayValue.Should().Be((string)display.Value!);

        questions.Should().ContainKey("dhe_outreach_notes");
        questions["weekly_availability"].Config.Rows!.Select(r => r.Code).Should().Equal("weekdays", "weekends");

        form.MissingRequired.Select(m => m.QuestionKey).Should().Contain(["home_address", "profile_signature"])
            .And.NotContain(["income_per_person", "high_school_display", "dhe_outreach_notes"]);
    }

    [Fact]
    public async Task Portal_forms_never_carry_hidden_questions()
    {
        var draft = await _host.TemplateIdAsync("student_profile", 2);
        var form = await _host.Query(async db =>
        {
            var index = new ProfileCatalogIndex(await new ProfileRepository(db).LoadCatalogAsync(false, default));
            var categories = await new ReferenceRepository(db).GetChoiceCategoriesAsync(default);
            return ProfileFormBuilder.Build(index, index.Template(draft)!, null, categories, null, new DateOnly(2027, 3, 14),
                new ProfileFormOptions(HideDheOnly: false, IncludeHidden: false, GuardianFullName: "Ana Santos"));
        });

        form.Sections.Single(s => s.Key == Household).Questions.Select(q => q.Key).Should().NotContain("dhe_outreach_notes");
        form.Facts[ProfileFacts.GuardianFullName].Should().Be("Ana Santos");
    }

    [Fact]
    public async Task The_check_validates_shown_questions_and_computes_calculations()
    {
        var draft = await _host.TemplateIdAsync("student_profile", 2);
        var request = new PreviewCheckRequest
        {
            StudentId = await MayaIdAsync(),
            Values = Values(new
            {
                household_size = 2,
                household_income = 50000,
                high_school_gpa = 3.456,
                home_address = new { line1 = "12 Example St", line2 = (string?)null, city = "Lawrence", state = "MA", postalCode = "1841" },
                profile_signature = "Someone Else",
                weekly_availability = new { weekdays = new[] { "night" } },
                first_generation = "yes",
            }),
            Entries = new Dictionary<string, IReadOnlyList<PreviewCheckEntry>>
            {
                ["siblings_in_college"] = [new PreviewCheckEntry("entry-1", Values(new { sibling_college = " " }))],
            },
        };

        var result = await _host.Templates(ProfileTestHost.Analyst(), s => s.PreviewCheckAsync(draft, request, default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Calculated["income_per_person"].Should().Be(25000d);
        var errors = result.Data.Errors;
        Codes(errors, Household, "high_school_gpa").Should().Equal("decimals");
        Codes(errors, Household, "home_address").Should().Equal("address.postalCode");
        Codes(errors, Household, "profile_signature").Should().Equal("signature");
        Codes(errors, Household, "weekly_availability").Should().Equal("matrix.cell");
        Codes(errors, Household, "first_generation").Should().Equal("type");
        Codes(errors, "about_you", "first_generation").Should().Equal("type");
        errors.Should().ContainSingle(e => e.SectionKey == "siblings_in_college")
            .Which.Should().BeEquivalentTo(new { EntryId = "entry-1", QuestionKey = "sibling_college", Codes = new[] { "required" } });
        errors.Should().NotContain(e => e.QuestionKey == "household_income" || e.QuestionKey == "income_per_person" || e.QuestionKey == "dhe_outreach_notes");
    }

    [Fact]
    public async Task The_check_skips_hidden_sections_and_saves_nothing()
    {
        var draft = await _host.TemplateIdAsync("student_profile", 2);
        var answersBefore = await _host.Query(db => db.ProfileAnswers.CountAsync());
        var request = new PreviewCheckRequest
        {
            StudentId = await MayaIdAsync(),
            Values = Values(new { has_siblings_in_college = false }),
            Entries = new Dictionary<string, IReadOnlyList<PreviewCheckEntry>>
            {
                ["siblings_in_college"] = [new PreviewCheckEntry("entry-1", Values(new { sibling_college = "" }))],
            },
        };

        var result = await _host.Templates(ProfileTestHost.Analyst(), s => s.PreviewCheckAsync(draft, request, default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Errors.Should().NotContain(e => e.SectionKey == "siblings_in_college");
        (await _host.Query(db => db.ProfileAnswers.CountAsync())).Should().Be(answersBefore);
    }

    [Fact]
    public async Task The_check_has_the_preview_scope()
    {
        var draft = await _host.TemplateIdAsync("student_profile", 2);
        var claim = await _host.TemplateIdAsync("umass_lowell_claim", 1);
        var lowell = ProfileTestHost.College(await _host.InstitutionIdAsync("UML"));

        (await _host.Templates(lowell, s => s.PreviewCheckAsync(draft, new PreviewCheckRequest(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Templates(lowell, s => s.PreviewCheckAsync(claim, new PreviewCheckRequest { StudentId = Guid.NewGuid() }, default)))
            .Kind.Should().Be(ServiceResultKind.NotFound);
        var empty = await _host.Templates(lowell, s => s.PreviewCheckAsync(claim, new PreviewCheckRequest(), default));
        empty.Success.Should().BeTrue();
        empty.Data!.Errors.Select(e => e.QuestionKey).Should().Equal("uml_orientation_session");
        (await _host.Templates(ProfileTestHost.Analyst(), s => s.PreviewCheckAsync(draft, new PreviewCheckRequest { StudentId = Guid.NewGuid() }, default)))
            .Kind.Should().Be(ServiceResultKind.NotFound);
    }

    [Fact]
    public async Task The_check_refuses_entries_without_an_id()
    {
        var draft = await _host.TemplateIdAsync("student_profile", 2);
        var request = new PreviewCheckRequest
        {
            Entries = new Dictionary<string, IReadOnlyList<PreviewCheckEntry>> { ["siblings_in_college"] = [new PreviewCheckEntry(" ", null)] },
        };

        var result = await _host.Templates(ProfileTestHost.Analyst(), s => s.PreviewCheckAsync(draft, request, default));

        result.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task The_seeded_draft_is_ready_to_publish()
    {
        var draft = await _host.TemplateIdAsync("student_profile", 2);

        var problems = await _host.Templates(ProfileTestHost.Administrator(), s => s.ValidateAsync(draft, default));

        problems.Data.Should().BeEmpty();
    }

    [Fact]
    public async Task Publish_reports_references_and_calculations_to_questions_turned_off()
    {
        var admin = ProfileTestHost.Administrator();
        var middleName = await CreateQuestionAsync("nickname", ProfileFieldType.ShortText, new ProfileQuestionConfig());
        var echo = await CreateQuestionAsync("nickname_again", ProfileFieldType.Reference, new ProfileQuestionConfig { ReferenceKey = "nickname" });
        var length = await CreateQuestionAsync("nickname_length", ProfileFieldType.Calculation,
            new ProfileQuestionConfig { Expression = "len({nickname})", ResultType = "number" });
        var section = await _host.Library(admin, s => s.CreateSectionAsync(new SaveProfileSectionRequest
        {
            Item = new ProfileSectionItem
            {
                SectionKey = "nicknames",
                Title = "Nicknames",
                Questions = [new(middleName.Id, 1, false, null, true), new(echo.Id, 2, false, null, true), new(length.Id, 3, false, null, true)],
            },
            Reason = Reason,
        }, default));
        var template = await _host.Templates(admin, s => s.CreateAsync(new SaveProfileTemplateRequest
        {
            Code = "nickname_profile",
            Name = "Nickname profile",
            Purpose = ProfileTemplatePurpose.Profile,
            Audience = ProfileAudience.Student,
            TermCode = "FA2027",
            SectionIds = [section.Data!.Id],
        }, default));
        var turnedOff = await _host.Library(admin, s => s.UpdateQuestionAsync(middleName.Id, new SaveProfileQuestionRequest
        {
            Item = new ProfileQuestionItem { QuestionKey = "nickname", Label = "Nickname", FieldType = ProfileFieldType.ShortText, IsActive = false },
            Reason = Reason,
        }, default));
        turnedOff.Success.Should().BeTrue(turnedOff.Message);

        var problems = await _host.Templates(admin, s => s.ValidateAsync(template.Data!.Id, default));

        problems.Data!.Where(p => p.Message.Contains("refers to \"nickname\"", StringComparison.Ordinal)).Select(p => p.QuestionKey)
            .Should().BeEquivalentTo(["nickname_again", "nickname_length"]);
    }

    private async Task<ProfileQuestionAdminDto> CreateQuestionAsync(string key, ProfileFieldType type, ProfileQuestionConfig config)
    {
        var result = await _host.Library(ProfileTestHost.Administrator(), s => s.CreateQuestionAsync(new SaveProfileQuestionRequest
        {
            Item = new ProfileQuestionItem { QuestionKey = key, Label = key, FieldType = type, Config = config },
            Reason = Reason,
        }, default));
        result.Success.Should().BeTrue(result.Message);
        return result.Data!;
    }

    private static IReadOnlyList<string> Codes(IReadOnlyList<PreviewCheckErrorDto> errors, string sectionKey, string questionKey) =>
        errors.SingleOrDefault(e => e.SectionKey == sectionKey && e.EntryId == null && e.QuestionKey == questionKey)?.Codes ?? [];

    private static Dictionary<string, JsonElement> Values(object values) =>
        JsonSerializer.SerializeToElement(values).EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());

    private Task<Guid> MayaIdAsync() =>
        _host.Query(db => db.Students.Where(s => s.Sasid == Infrastructure.Seeding.StudentSeed.MayaSasid).Select(s => s.Id).SingleAsync());
}
