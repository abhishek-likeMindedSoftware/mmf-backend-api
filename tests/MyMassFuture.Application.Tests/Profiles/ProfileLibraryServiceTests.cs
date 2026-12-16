using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Profiles;

/// <summary>The section library, the question bank and the console pick lists (03-business-rules.md section 2.1).</summary>
public sealed class ProfileLibraryServiceTests : IAsyncLifetime
{
    private const string Reason = "Requested by the program office for Fall 2027.";

    private readonly ProfileTestHost _host = new();

    public Task InitializeAsync() => _host.SeedAsync();

    public Task DisposeAsync()
    {
        _host.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Adds_a_question_and_audits_the_reason()
    {
        var request = new SaveProfileQuestionRequest
        {
            Item = new ProfileQuestionItem
            {
                QuestionKey = "intended_major",
                Label = "What do you plan to study?",
                FieldType = ProfileFieldType.ShortText,
                Config = new ProfileQuestionConfig { MaxLength = 80 },
                Translations = new Dictionary<string, QuestionTranslationDto> { ["es"] = new("¿Qué piensas estudiar?", null, null) },
            },
            Reason = Reason,
        };

        var result = await _host.Library(ProfileTestHost.Administrator(), s => s.CreateQuestionAsync(request, default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Config.MaxLength.Should().Be(80);
        result.Data.Translations.Should().ContainKey("es");
        (await _host.Query(db => db.AuditLogs.AnyAsync(a => a.EntityId == result.Data.Id && a.Reason == Reason))).Should().BeTrue();

        var again = await _host.Library(ProfileTestHost.Administrator(), s => s.CreateQuestionAsync(request, default));
        again.ErrorCode.Should().Be(ProfileErrorCodes.KeyTaken);
    }

    [Fact]
    public async Task An_answered_question_keeps_its_key_type_and_choices()
    {
        var question = await QuestionAsync("first_generation");
        question.AnswerCount.Should().Be(1);

        var renamedKey = await UpdateQuestionAsync(question, key: "first_gen");
        renamedKey.Kind.Should().Be(ServiceResultKind.Conflict);
        renamedKey.ErrorCode.Should().Be(ProfileErrorCodes.QuestionInUse);

        var newType = await UpdateQuestionAsync(question, type: ProfileFieldType.ShortText);
        newType.ErrorCode.Should().Be(ProfileErrorCodes.QuestionInUse);

        var newLabel = await UpdateQuestionAsync(question, label: "Are you the first in your family to go to college?");
        newLabel.Success.Should().BeTrue(newLabel.Message);
    }

    [Fact]
    public async Task A_question_in_a_published_template_cannot_be_turned_off()
    {
        var honors = await QuestionAsync("uml_honors_interest");
        honors.AnswerCount.Should().Be(0);

        var result = await UpdateQuestionAsync(honors, active: false);

        result.Kind.Should().Be(ServiceResultKind.Conflict);
        result.ErrorCode.Should().Be(ProfileErrorCodes.QuestionInUse);
    }

    [Fact]
    public async Task Changes_need_a_reason()
    {
        var question = await QuestionAsync("mobile_phone");

        var result = await UpdateQuestionAsync(question, reason: "");

        result.ErrorCode.Should().Be(ErrorCodes.ReasonRequired);
    }

    [Fact]
    public async Task Sections_nest_one_level_only()
    {
        var siblings = await _host.SectionIdAsync("siblings_in_college");
        var request = new SaveProfileSectionRequest
        {
            Item = new ProfileSectionItem { SectionKey = "sibling_details", Title = "Sibling details", ParentSectionId = siblings, SortOrder = 1 },
            Reason = Reason,
        };

        var result = await _host.Library(ProfileTestHost.Administrator(), s => s.CreateSectionAsync(request, default));

        result.ErrorCode.Should().Be(ProfileErrorCodes.SectionTooDeep);
    }

    [Fact]
    public async Task A_section_key_is_unique()
    {
        var request = new SaveProfileSectionRequest
        {
            Item = new ProfileSectionItem { SectionKey = "contact", Title = "Contact again", SortOrder = 9 },
            Reason = Reason,
        };

        var result = await _host.Library(ProfileTestHost.Administrator(), s => s.CreateSectionAsync(request, default));

        result.ErrorCode.Should().Be(ProfileErrorCodes.KeyTaken);
    }

    [Fact]
    public async Task Lists_sections_and_questions_with_their_use()
    {
        var sections = await _host.Library(ProfileTestHost.Analyst(), s => s.GetSectionsAsync(default));
        var questions = await _host.Library(ProfileTestHost.Analyst(), s => s.GetQuestionsAsync(default));

        sections.Data!.Items.Should().HaveCount(10);
        sections.Data.Items.Single(s => s.SectionKey == "about_you").SubSectionIds.Should().ContainSingle();
        questions.Data!.Items.Should().HaveCount(34);
        questions.Data.Items.Single(q => q.QuestionKey == "email").BoundField.Should().Be("Student.Email");
        questions.Data.Items.Single(q => q.QuestionKey == "support_needs").UsedInSections.Select(u => u.SectionKey).Should().Equal("about_you");
    }

    [Fact]
    public async Task The_lookups_scope_colleges_and_list_choice_categories()
    {
        var lowellId = await _host.InstitutionIdAsync("UML");

        var staff = await _host.Lookups(ProfileTestHost.Analyst(), s => s.GetLookupsAsync(default));
        var college = await _host.Lookups(ProfileTestHost.College(lowellId), s => s.GetLookupsAsync(default));

        staff.Data!.Institutions.Should().HaveCount(28);
        staff.Data.Terms.Select(t => t.Code).Should().Contain("FA2027");
        var supportNeeds = staff.Data.ChoiceCategories.Single(c => c.Code == "SupportNeeds");
        supportNeeds.Name.Should().Be("Support needs");
        supportNeeds.Choices.Select(c => c.Code).Should().Contain("HELP_WITH_FINANCIAL_AID");
        college.Data!.Institutions.Select(i => i.Code).Should().Equal("UML");
    }

    [Fact]
    public async Task The_lookups_list_every_active_category_with_its_name_even_with_no_values()
    {
        await _host.Query(async db =>
        {
            db.LookupCategories.Add(new LookupCategory { Code = "FavoriteColor", Name = "Favorite colors", SortOrder = 50 });
            db.LookupCategories.Add(new LookupCategory { Code = "OldList", Name = "Old list", SortOrder = 51, IsActive = false });
            return await db.SaveChangesAsync();
        });

        var lookups = await _host.Lookups(ProfileTestHost.Analyst(), s => s.GetLookupsAsync(default));

        var favorite = lookups.Data!.ChoiceCategories.Single(c => c.Code == "FavoriteColor");
        favorite.Name.Should().Be("Favorite colors");
        favorite.Choices.Should().BeEmpty();
        lookups.Data.ChoiceCategories.Should().NotContain(c => c.Code == "OldList");
    }

    [Fact]
    public async Task A_choice_question_needs_an_active_lookup_category()
    {
        await _host.Query(async db =>
        {
            db.LookupCategories.Add(new LookupCategory { Code = "OldList", Name = "Old list", SortOrder = 51, IsActive = false });
            return await db.SaveChangesAsync();
        });

        (await CreateQuestionAsync("unknown_list", ProfileFieldType.SingleChoice, new ProfileQuestionConfig(), "NotAList"))
            .ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        (await CreateQuestionAsync("inactive_list", ProfileFieldType.SingleChoice, new ProfileQuestionConfig(), "OldList"))
            .ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        var created = await CreateQuestionAsync("contact_window", ProfileFieldType.SingleChoice, new ProfileQuestionConfig(), "ContactTime");
        created.Success.Should().BeTrue(created.Message);
    }

    [Fact]
    public async Task Finds_students_by_name_or_sasid_ending()
    {
        var byName = await _host.Lookups(ProfileTestHost.Analyst(), s => s.SearchStudentsAsync("Santos", default));
        var bySasid = await _host.Lookups(ProfileTestHost.Analyst(), s => s.SearchStudentsAsync("5678", default));
        var tooShort = await _host.Lookups(ProfileTestHost.Analyst(), s => s.SearchStudentsAsync("S", default));

        byName.Data!.Should().Contain(s => s.FirstName == "Maya").And.HaveCountLessThanOrEqualTo(10);
        bySasid.Data!.Should().Contain(s => s.FirstName == "Maya" && s.SasidLast4 == "5678");
        tooShort.Data!.Should().BeEmpty();
    }

    [Fact]
    public async Task Keeps_only_the_config_keys_of_the_type()
    {
        var result = await CreateQuestionAsync("nickname", ProfileFieldType.ShortText,
            new ProfileQuestionConfig { MaxLength = 40, Min = 3, Expression = "1", Markdown = "x", Pattern = "[A-Za-z ]+" });

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Config.Should().Be(new ProfileQuestionConfig { MaxLength = 40, Pattern = "[A-Za-z ]+" });
        var stored = await _host.Query(db => db.ProfileQuestions.Where(q => q.QuestionKey == "nickname").Select(q => q.ConfigJson).SingleAsync());
        stored.Should().NotContain("min\"").And.NotContain("expression").And.NotContain("markdown");
    }

    [Theory]
    [MemberData(nameof(BadConfigs))]
    public async Task Refuses_a_config_outside_the_limits(ProfileFieldType type, string? category, ProfileQuestionConfig config, string errorKey)
    {
        var result = await CreateQuestionAsync("bad_config", type, config, category);

        result.ErrorCode.Should().Be(ErrorCodes.ValidationFailed, result.Message);
        result.Errors.Should().ContainKey(errorKey);
    }

    public static TheoryData<ProfileFieldType, string?, ProfileQuestionConfig, string> BadConfigs() => new()
    {
        { ProfileFieldType.ShortText, null, new ProfileQuestionConfig { MaxLength = 501 }, "config.maxLength" },
        { ProfileFieldType.ShortText, null, new ProfileQuestionConfig { MinLength = 10, MaxLength = 5 }, "config.minLength" },
        { ProfileFieldType.ShortText, null, new ProfileQuestionConfig { Pattern = "([a-z" }, "config.pattern" },
        { ProfileFieldType.Year, null, new ProfileQuestionConfig { Min = 1800 }, "config.min" },
        { ProfileFieldType.Number, null, new ProfileQuestionConfig { Min = 5, Max = 1 }, "config.min" },
        { ProfileFieldType.Decimal, null, new ProfileQuestionConfig { Decimals = 5 }, "config.decimals" },
        { ProfileFieldType.Date, null, new ProfileQuestionConfig { MinDate = "2027-02-30" }, "config.minDate" },
        { ProfileFieldType.Date, null, new ProfileQuestionConfig { DateRule = "someday" }, "config.dateRule" },
        { ProfileFieldType.Ranking, "CollegePriority", new ProfileQuestionConfig { AllowedChoices = ["COST", "PRESTIGE"] }, "config.allowedChoices" },
        { ProfileFieldType.MultiChoice, "SupportNeeds", new ProfileQuestionConfig { MinSelections = 3, MaxSelections = 1 }, "config.minSelections" },
        { ProfileFieldType.File, null, new ProfileQuestionConfig { AcceptedFileTypes = ["exe"] }, "config.acceptedFileTypes" },
        { ProfileFieldType.Address, null, new ProfileQuestionConfig { AllowedStates = ["MA", "XX"] }, "config.allowedStates" },
        { ProfileFieldType.Matrix, null, new ProfileQuestionConfig { Columns = [new("day", "Day")] }, "config.rows" },
        { ProfileFieldType.Matrix, null, new ProfileQuestionConfig { Rows = [new("fall", "Fall")], Columns = [new("day", "Day"), new("day", "Again")] }, "config.columns" },
        { ProfileFieldType.Matrix, null, new ProfileQuestionConfig { Rows = [new("fall", "Fall")], Columns = [new("day", "Day")], LockedCells = ["fall:night"] }, "config.lockedCells" },
        { ProfileFieldType.Acknowledgement, null, new ProfileQuestionConfig(), "config.statement" },
        { ProfileFieldType.Signature, null, new ProfileQuestionConfig { MatchFact = "student.email" }, "config.matchFact" },
        { ProfileFieldType.Content, null, new ProfileQuestionConfig(), "config.markdown" },
        { ProfileFieldType.Display, null, new ProfileQuestionConfig { Source = "student.favoriteColor" }, "config.source" },
        { ProfileFieldType.Display, null, new ProfileQuestionConfig { Source = "answer:no_such_question" }, "config.source" },
        { ProfileFieldType.Reference, null, new ProfileQuestionConfig(), "config.referenceKey" },
        { ProfileFieldType.Reference, null, new ProfileQuestionConfig { ReferenceKey = "bad_config" }, "config.referenceKey" },
        { ProfileFieldType.Reference, null, new ProfileQuestionConfig { ReferenceKey = "first_name" }, "config.referenceKey" },
        { ProfileFieldType.Reference, null, new ProfileQuestionConfig { ReferenceKey = "income_per_person" }, "config.referenceKey" },
        { ProfileFieldType.Calculation, null, new ProfileQuestionConfig { Expression = "1 +", ResultType = "number" }, "config.expression" },
        { ProfileFieldType.Calculation, null, new ProfileQuestionConfig { Expression = "{no_such_question} * 2", ResultType = "number" }, "config.expression" },
        { ProfileFieldType.Calculation, null, new ProfileQuestionConfig { Expression = "{student.favoriteColor}", ResultType = "text" }, "config.expression" },
        { ProfileFieldType.Calculation, null, new ProfileQuestionConfig { Expression = "{bad_config} + 1", ResultType = "number" }, "config.expression" },
        { ProfileFieldType.Calculation, null, new ProfileQuestionConfig { Expression = "1" }, "config.resultType" },
        { ProfileFieldType.Hidden, null, new ProfileQuestionConfig { DefaultValue = new string('x', 501) }, "config.defaultValue" },
    };

    [Fact]
    public async Task A_ranking_needs_a_list_of_choices()
    {
        var result = await CreateQuestionAsync("ranked", ProfileFieldType.Ranking, new ProfileQuestionConfig { MaxItems = 2 });

        result.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        result.Message.Should().Be("Choose the list of choices.");
    }

    [Fact]
    public async Task Saves_a_calculation_that_reads_known_facts_and_questions()
    {
        var result = await CreateQuestionAsync("years_to_start", ProfileFieldType.Calculation,
            new ProfileQuestionConfig { Expression = "{expected_start_year} - {student.graduationYear}", ResultType = "number", Decimals = 0 });

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Config.Expression.Should().Be("{expected_start_year} - {student.graduationYear}");
    }

    [Fact]
    public async Task Calculations_cannot_refer_to_each_other_in_a_loop()
    {
        var doubled = await CreateQuestionAsync("income_doubled", ProfileFieldType.Calculation,
            new ProfileQuestionConfig { Expression = "{income_per_person} * 2", ResultType = "currency" });
        doubled.Success.Should().BeTrue(doubled.Message);

        var perPerson = await QuestionAsync("income_per_person");
        var request = new SaveProfileQuestionRequest
        {
            Item = new ProfileQuestionItem
            {
                QuestionKey = perPerson.QuestionKey,
                Label = perPerson.Label,
                FieldType = perPerson.FieldType,
                Config = perPerson.Config with { Expression = "{income_doubled} / 2" },
            },
            Reason = Reason,
        };

        var result = await _host.Library(ProfileTestHost.Administrator(), s => s.UpdateQuestionAsync(perPerson.Id, request, default));

        result.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        result.Errors.Should().ContainKey("config.expression");
    }

    private Task<ServiceResult<ProfileQuestionAdminDto>> CreateQuestionAsync(
        string key, ProfileFieldType type, ProfileQuestionConfig config, string? category = null)
    {
        var request = new SaveProfileQuestionRequest
        {
            Item = new ProfileQuestionItem { QuestionKey = key, Label = "A test question", FieldType = type, ChoiceCategory = category, Config = config },
            Reason = Reason,
        };
        return _host.Library(ProfileTestHost.Administrator(), s => s.CreateQuestionAsync(request, default));
    }

    private async Task<ProfileQuestionAdminDto> QuestionAsync(string key)
    {
        var id = await _host.QuestionIdAsync(key);
        return (await _host.Library(ProfileTestHost.Analyst(), s => s.GetQuestionAsync(id, default))).Data!;
    }

    private Task<ServiceResult<ProfileQuestionAdminDto>> UpdateQuestionAsync(
        ProfileQuestionAdminDto question, string? key = null, ProfileFieldType? type = null, string? label = null, bool? active = null, string reason = Reason)
    {
        var request = new SaveProfileQuestionRequest
        {
            Item = new ProfileQuestionItem
            {
                QuestionKey = key ?? question.QuestionKey,
                Label = label ?? question.Label,
                HelpText = question.HelpText,
                Placeholder = question.Placeholder,
                FieldType = type ?? question.FieldType,
                ChoiceCategory = question.ChoiceCategory,
                Config = question.Config,
                IncludeInDelivery = question.IncludeInDelivery,
                IsActive = active ?? question.IsActive,
                Translations = question.Translations,
            },
            Reason = reason,
        };
        return _host.Library(ProfileTestHost.Administrator(), s => s.UpdateQuestionAsync(question.Id, request, default));
    }
}
