using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Content;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Application.Tests.Operations;
using MyMassFuture.Core.Models;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.DTOs.Content;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Content;

/// <summary>
/// Content in the console (DHE_CONSOLE_PLAN.md section 8.3, 02-data-model.md section 9): staff read and preview, Program
/// Administrators change drafts, make versions, translate and publish; publishing retires the previous version.
/// </summary>
public sealed class ContentServiceTests : IDisposable
{
    private const string PortalUrl = "https://portal.example.org";

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Staff_read_every_type_and_others_are_refused()
    {
        await _host.SeedAsync();
        var readOnly = await _host.ReadOnlyAsync();

        foreach (var type in ContentTypes.All)
        {
            var page = await Content(readOnly, s => s.GetPageAsync(type, new GridQuery(), default));
            page.Success.Should().BeTrue(type);
            // Everything is Published except claim_next_steps version 1, Retired under version 2 to show a history.
            page.Data!.Items.Should().NotBeEmpty(type).And.OnlyContain(
                r => r.Status == PublishStatus.Published
                    || (r.Key == ContentBlockKeys.ClaimNextSteps && r.Version == 1 && r.Status == PublishStatus.Retired), type);
        }

        var history = (await Content(readOnly, s => s.GetPageAsync(ContentTypes.Blocks,
            new GridQuery { Filter = [$"key:eq:{ContentBlockKeys.ClaimNextSteps}"] }, default))).Data!;
        history.Items.OrderBy(r => r.Version).Select(r => (r.Version, r.Status))
            .Should().Equal((1, PublishStatus.Retired), (2, PublishStatus.Published));

        var blocks = (await Content(readOnly, s => s.GetPageAsync(ContentTypes.Blocks, new GridQuery { Filter = ["language:eq:es"] }, default))).Data!;
        blocks.Items.Select(r => r.Key).Should().BeEquivalentTo([ContentBlockKeys.LandingFaq, ContentBlockKeys.HelpFaq]);

        var college = FakeCurrentUser.Staff("dana", RoleConstants.InstitutionUser);
        college.InstitutionId = Guid.NewGuid();
        (await Content(college, s => s.GetPageAsync(ContentTypes.Blocks, new GridQuery(), default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await Content(readOnly, s => s.GetPageAsync("letters", new GridQuery(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await Content(readOnly, s => s.GetAsync(ContentTypes.Blocks, Guid.NewGuid(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
    }

    [Fact]
    public async Task Readers_see_every_action_closed_with_the_reason()
    {
        await _host.SeedAsync();
        var id = await BlockIdAsync(ContentBlockKeys.ClaimNextSteps, "en");

        var detail = (await Content(await _host.LuisAsync(), s => s.GetAsync(ContentTypes.Blocks, id, default))).Data!;

        detail.Format.Should().Be(ContentFormats.Markdown);
        detail.Body.Should().Contain("{{institution}}");
        detail.MergeFields.Should().Contain(EmailMergeFields.Institution);
        detail.Actions.Should().OnlyContain(a => !a.Allowed && a.Reason != null);
    }

    [Fact]
    public async Task An_administrator_edits_a_new_version_and_publishing_retires_the_previous_one()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var published = await BlockIdAsync(ContentBlockKeys.ClaimNextSteps, "en");

        var draft = await Content(erin, s => s.NewVersionAsync(ContentTypes.Blocks, published, default));
        draft.Success.Should().BeTrue(draft.Message);
        draft.Data!.Version.Should().Be(3);
        draft.Data.Status.Should().Be(PublishStatus.Draft);
        draft.Data.Actions.Should().Contain(a => a.Action == ContentService.ActionPublish && a.Allowed);

        var edit = new UpdateContentRequest("We send your claim to {{institution}} today.", Title: "Next steps", Page: "claim");
        var saved = await Content(erin, s => s.UpdateAsync(ContentTypes.Blocks, draft.Data.Id, edit, default));
        saved.Data!.Body.Should().Be(edit.Body);
        saved.Data.Title.Should().Be("Next steps");

        var publish = await Content(erin, s => s.PublishAsync(ContentTypes.Blocks, draft.Data.Id, default));
        publish.Success.Should().BeTrue(publish.Message);
        publish.Data!.Status.Should().Be(PublishStatus.Published);
        publish.Data.PublishedBy.Should().Be(erin.UserName);
        publish.Data.PublishedAt.Should().NotBeNull();

        var versions = await _host.Query(db => db.ContentBlocks
            .Where(b => b.Key == ContentBlockKeys.ClaimNextSteps && b.Language == "en")
            .OrderBy(b => b.Version)
            .Select(b => b.Status)
            .ToListAsync());
        versions.Should().Equal(PublishStatus.Retired, PublishStatus.Retired, PublishStatus.Published);
        (await _host.Query(db => db.AuditLogs.CountAsync(a => a.EntityId == draft.Data.Id && a.Action == ContentService.AuditPublished))).Should().Be(1);

        // A published version cannot change.
        (await Content(erin, s => s.UpdateAsync(ContentTypes.Blocks, published, edit, default))).ErrorCode.Should().Be(ContentErrorCodes.NotDraft);
        (await Content(erin, s => s.PublishAsync(ContentTypes.Blocks, published, default))).ErrorCode.Should().Be(ContentErrorCodes.NotDraft);
    }

    [Fact]
    public async Task There_is_one_draft_per_key_and_language()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var published = await AcknowledgmentIdAsync(AcknowledgmentCodes.EnrollIntent);

        var draft = await Content(erin, s => s.NewVersionAsync(ContentTypes.Acknowledgments, published, default));
        draft.Data!.Version.Should().Be(4);
        draft.Data.IsRequired.Should().BeTrue();

        var again = await Content(erin, s => s.NewVersionAsync(ContentTypes.Acknowledgments, published, default));
        again.Kind.Should().Be(ServiceResultKind.Conflict);
        again.ErrorCode.Should().Be(ContentErrorCodes.DraftExists);

        var detail = (await Content(erin, s => s.GetAsync(ContentTypes.Acknowledgments, published, default))).Data!;
        detail.Actions.Should().Contain(a => a.Action == ContentService.ActionNewVersion && !a.Allowed && a.Reason!.Contains("Version 4"));
        detail.Actions.Should().Contain(a => a.Action == ContentService.ActionTranslate && !a.Allowed);
    }

    [Fact]
    public async Task An_administrator_adds_an_acknowledgment_and_students_see_it_once_it_is_published()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();

        var created = await Content(erin, s => s.CreateAsync(ContentTypes.Acknowledgments,
            new CreateContentRequest("media_release", "I allow {{institution}} to contact me.", IsRequired: false), default));

        created.Success.Should().BeTrue(created.Message);
        created.Data!.Version.Should().Be(1);
        created.Data.Status.Should().Be(PublishStatus.Draft);
        created.Data.IsRequired.Should().BeFalse();
        created.Data.SortOrder.Should().Be(4, "it comes after the three seeded acknowledgments");
        (await _host.Query(db => db.AuditLogs.CountAsync(a => a.EntityId == created.Data.Id && a.Action == ContentService.AuditCreated))).Should().Be(1);

        // A draft is not shown to students; publishing makes it live.
        var live = () => _host.Query(db => db.AcknowledgmentTemplates.Where(t => t.Status == PublishStatus.Published).Select(t => t.Code).ToListAsync());
        (await live()).Should().NotContain("media_release");
        (await Content(erin, s => s.PublishAsync(ContentTypes.Acknowledgments, created.Data.Id, default))).Success.Should().BeTrue();
        (await live()).Should().Contain("media_release");
    }

    [Theory]
    [InlineData("Bad Code")]
    [InlineData("1abc")]
    [InlineData("ab")]
    [InlineData("")]
    public async Task A_new_acknowledgment_needs_a_valid_code_and_text(string code)
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();

        var result = await Content(erin, s => s.CreateAsync(ContentTypes.Acknowledgments, new CreateContentRequest(code, "Text"), default));
        result.Kind.Should().Be(ServiceResultKind.Invalid);

        var noText = await Content(erin, s => s.CreateAsync(ContentTypes.Acknowledgments, new CreateContentRequest("valid_code", " "), default));
        noText.Kind.Should().Be(ServiceResultKind.Invalid);
    }

    [Fact]
    public async Task A_new_acknowledgment_cannot_reuse_a_code_or_use_an_unknown_merge_field()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();

        var reused = await Content(erin, s => s.CreateAsync(ContentTypes.Acknowledgments,
            new CreateContentRequest(AcknowledgmentCodes.OneClaim, "Text"), default));
        reused.Kind.Should().Be(ServiceResultKind.Conflict);
        reused.ErrorCode.Should().Be(ContentErrorCodes.KeyExists);

        var unknown = await Content(erin, s => s.CreateAsync(ContentTypes.Acknowledgments,
            new CreateContentRequest("with_unknown", "Hello {{nickname}}"), default));
        unknown.ErrorCode.Should().Be(ContentErrorCodes.MergeFieldUnknown);
    }

    [Fact]
    public async Task Consents_and_blocks_cannot_be_created_and_only_administrators_create()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();

        (await Content(erin, s => s.CreateAsync(ContentTypes.Consents, new CreateContentRequest("new_consent", "Text"), default)))
            .Kind.Should().Be(ServiceResultKind.Invalid);
        (await Content(erin, s => s.CreateAsync(ContentTypes.Blocks, new CreateContentRequest("new_block", "Text"), default)))
            .Kind.Should().Be(ServiceResultKind.Invalid);
        (await Content(await _host.LuisAsync(), s => s.CreateAsync(ContentTypes.Acknowledgments, new CreateContentRequest("by_analyst", "Text"), default)))
            .Kind.Should().Be(ServiceResultKind.Forbidden);
        (await Content(await _host.LuisAsync(), s => s.CreateAsync(ContentTypes.EmailTemplates,
            new CreateContentRequest(EmailTemplateCodes.GuardianConsent, "<p>Hi</p>", Language: "es", Subject: "Hola"), default)))
            .Kind.Should().Be(ServiceResultKind.Forbidden);
    }

    [Fact]
    public async Task The_email_codes_list_every_system_code_with_the_languages_it_has()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();

        var codes = await Content(luis, s => s.GetCodesAsync(ContentTypes.EmailTemplates, default));

        codes.Success.Should().BeTrue(codes.Message);
        codes.Data!.Select(c => c.Code).Should().Equal(EmailTemplateCodes.All.Select(c => c.Code));
        codes.Data.Should().OnlyContain(c => c.Description.Length > 0);
        codes.Data.Single(c => c.Code == EmailTemplateCodes.GuardianConsent).Languages.Should().Equal("en");

        // Acknowledgment codes are chosen by DHE, so there is no list.
        (await Content(luis, s => s.GetCodesAsync(ContentTypes.Acknowledgments, default))).Kind.Should().Be(ServiceResultKind.Invalid);
        (await Content(luis, s => s.GetCodesAsync("letters", default))).Kind.Should().Be(ServiceResultKind.NotFound);
    }

    [Fact]
    public async Task An_administrator_adds_an_email_template_for_a_system_code_in_a_new_language()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var request = new CreateContentRequest(
            EmailTemplateCodes.GuardianConsent, "<p>{{preferred_name}} necesita su consentimiento.</p>", Language: "ES", Subject: "Consentimiento para {{preferred_name}}");

        var created = await Content(erin, s => s.CreateAsync(ContentTypes.EmailTemplates, request, default));

        created.Success.Should().BeTrue(created.Message);
        created.Data!.Key.Should().Be(EmailTemplateCodes.GuardianConsent);
        created.Data.Language.Should().Be("es");
        created.Data.Version.Should().Be(1);
        created.Data.Status.Should().Be(PublishStatus.Draft);
        created.Data.Subject.Should().Be(request.Subject);
        (await _host.Query(db => db.AuditLogs.CountAsync(a => a.EntityId == created.Data.Id && a.Action == ContentService.AuditCreated))).Should().Be(1);

        // The same code and language again, or a language that already has the code, is a conflict.
        (await Content(erin, s => s.CreateAsync(ContentTypes.EmailTemplates, request, default))).ErrorCode.Should().Be(ContentErrorCodes.KeyExists);
        (await Content(erin, s => s.CreateAsync(ContentTypes.EmailTemplates, request with { Language = "en" }, default)))
            .ErrorCode.Should().Be(ContentErrorCodes.KeyExists);
    }

    [Fact]
    public async Task A_new_email_template_needs_a_system_code_a_language_a_subject_and_known_merge_fields()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var valid = new CreateContentRequest(EmailTemplateCodes.NewOffer, "<p>Hi</p>", Language: "zh", Subject: "New offer");

        // A code nothing sends would never be used.
        var custom = await Content(erin, s => s.CreateAsync(ContentTypes.EmailTemplates, valid with { Code = "fafsa_reminder" }, default));
        custom.Kind.Should().Be(ServiceResultKind.Invalid);
        custom.Errors.Should().ContainKey("code");

        (await Content(erin, s => s.CreateAsync(ContentTypes.EmailTemplates, valid with { Language = "xx" }, default))).Errors.Should().ContainKey("language");
        (await Content(erin, s => s.CreateAsync(ContentTypes.EmailTemplates, valid with { Language = null }, default))).Errors.Should().ContainKey("language");
        (await Content(erin, s => s.CreateAsync(ContentTypes.EmailTemplates, valid with { Subject = " " }, default))).Errors.Should().ContainKey("subject");
        (await Content(erin, s => s.CreateAsync(ContentTypes.EmailTemplates, valid with { Body = "" }, default))).Errors.Should().ContainKey("body");
        (await Content(erin, s => s.CreateAsync(ContentTypes.EmailTemplates, valid with { Subject = "Hi {{nickname}}" }, default)))
            .ErrorCode.Should().Be(ContentErrorCodes.MergeFieldUnknown);
    }

    [Fact]
    public async Task Retiring_the_live_acknowledgment_takes_it_away_from_students_and_keeps_past_claims()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var live = await AcknowledgmentIdAsync(AcknowledgmentCodes.OneClaim);

        var retired = await Content(erin, s => s.RetireAsync(ContentTypes.Acknowledgments, live, default));

        retired.Success.Should().BeTrue(retired.Message);
        retired.Data!.Status.Should().Be(PublishStatus.Retired);
        (await _host.Query(db => db.AcknowledgmentTemplates.CountAsync(t => t.Code == AcknowledgmentCodes.OneClaim && t.Status == PublishStatus.Published))).Should().Be(0);
        (await _host.Query(db => db.AuditLogs.CountAsync(a => a.EntityId == live && a.Action == ContentService.AuditRetired))).Should().Be(1);

        // The retired version is a record now: it cannot be retired again, and other types cannot be retired at all.
        (await Content(erin, s => s.RetireAsync(ContentTypes.Acknowledgments, live, default))).ErrorCode.Should().Be(ContentErrorCodes.NotPublished);
        var block = await BlockIdAsync(ContentBlockKeys.ClaimNextSteps, "en");
        (await Content(erin, s => s.RetireAsync(ContentTypes.Blocks, block, default))).Kind.Should().Be(ServiceResultKind.Invalid);
        (await Content(await _host.LuisAsync(), s => s.RetireAsync(ContentTypes.Acknowledgments, live, default))).Kind.Should().Be(ServiceResultKind.Forbidden);
    }

    [Fact]
    public async Task A_draft_acknowledgment_can_change_its_position()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var published = await AcknowledgmentIdAsync(AcknowledgmentCodes.InfoAccurate);
        var draft = (await Content(erin, s => s.NewVersionAsync(ContentTypes.Acknowledgments, published, default))).Data!;

        var saved = await Content(erin, s => s.UpdateAsync(ContentTypes.Acknowledgments, draft.Id, new UpdateContentRequest("Accurate.", IsRequired: true, SortOrder: 1), default));
        saved.Data!.SortOrder.Should().Be(1);

        var tooHigh = await Content(erin, s => s.UpdateAsync(ContentTypes.Acknowledgments, draft.Id, new UpdateContentRequest("Accurate.", IsRequired: true, SortOrder: 5000), default));
        tooHigh.Kind.Should().Be(ServiceResultKind.Invalid);
    }

    [Fact]
    public async Task Unknown_merge_fields_are_blocked_on_save_and_preview()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var published = await EmailIdAsync(EmailTemplateCodes.ClaimConfirmation, "en");
        var draft = (await Content(erin, s => s.NewVersionAsync(ContentTypes.EmailTemplates, published, default))).Data!;

        var bad = new UpdateContentRequest("<p>Hi {{first_name}}</p>", Subject: "Hello {{Institution}}");
        var saved = await Content(erin, s => s.UpdateAsync(ContentTypes.EmailTemplates, draft.Id, bad, default));
        saved.Kind.Should().Be(ServiceResultKind.Invalid);
        saved.ErrorCode.Should().Be(ContentErrorCodes.MergeFieldUnknown);
        saved.Message.Should().Contain("{{first_name}}").And.Contain("{{Institution}}");

        var preview = await Content(erin, s => s.PreviewAsync(new ContentPreviewRequest(ContentTypes.EmailTemplates, bad.Body, "en", bad.Subject), default));
        preview.ErrorCode.Should().Be(ContentErrorCodes.MergeFieldUnknown);

        // Account email fields belong to email templates only.
        var block = await Content(erin, s => s.PreviewAsync(new ContentPreviewRequest(ContentTypes.Blocks, "Go to {{action_link}}", "en"), default));
        block.ErrorCode.Should().Be(ContentErrorCodes.MergeFieldUnknown);

        var missingSubject = await Content(erin, s => s.UpdateAsync(ContentTypes.EmailTemplates, draft.Id, new UpdateContentRequest("<p>Hi</p>"), default));
        missingSubject.Errors.Should().ContainKey("subject");
    }

    [Fact]
    public async Task Translate_makes_a_draft_in_a_new_language_once()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var english = await BlockIdAsync(ContentBlockKeys.WelcomeIntro, "en");

        var spanish = await Content(erin, s => s.TranslateAsync(ContentTypes.Blocks, english, new TranslateContentRequest("es"), default));
        spanish.Success.Should().BeTrue(spanish.Message);
        spanish.Data!.Language.Should().Be("es");
        spanish.Data.Version.Should().Be(1);
        spanish.Data.Status.Should().Be(PublishStatus.Draft);
        spanish.Data.OtherLanguages.Should().Equal("en");

        (await Content(erin, s => s.TranslateAsync(ContentTypes.Blocks, english, new TranslateContentRequest("es"), default)))
            .ErrorCode.Should().Be(ContentErrorCodes.TranslationExists);
        (await Content(erin, s => s.TranslateAsync(ContentTypes.Blocks, english, new TranslateContentRequest("xx"), default)))
            .Errors.Should().ContainKey("language");

        var consent = await _host.Query(db => db.ConsentTemplates.Where(c => c.Code == ConsentCodes.ShareWithInstitution).Select(c => c.Id).SingleAsync());
        (await Content(erin, s => s.TranslateAsync(ContentTypes.Consents, consent, new TranslateContentRequest("es"), default)))
            .Errors.Should().ContainKey("language");
    }

    [Fact]
    public async Task Only_administrators_change_content()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var id = await BlockIdAsync(ContentBlockKeys.ClaimNextSteps, "en");

        (await Content(luis, s => s.NewVersionAsync(ContentTypes.Blocks, id, default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await Content(luis, s => s.PublishAsync(ContentTypes.Blocks, id, default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await Content(luis, s => s.TranslateAsync(ContentTypes.Blocks, id, new TranslateContentRequest("es"), default))).Kind.Should().Be(ServiceResultKind.Forbidden);
    }

    [Fact]
    public async Task Preview_renders_with_Mayas_data_and_encodes_values()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();

        var block = await Content(luis, s => s.PreviewAsync(
            new ContentPreviewRequest(ContentTypes.Blocks, "### Hi {{preferred_name}}\n\nYou are going to {{institution}}. <script>x</script>", "en"), default));
        block.Success.Should().BeTrue(block.Message);
        block.Data!.Html.Should().Contain("<h3").And.Contain("Hi Maya").And.NotContain("[institution]").And.NotContain("<script>");
        block.Data.Subject.Should().BeNull();

        var email = await Content(luis, s => s.PreviewAsync(
            new ContentPreviewRequest(ContentTypes.EmailTemplates, "<p><a href=\"{{portal_link}}\">Open</a> {{claim_number}}</p>", "en", "For {{preferred_name}}"), default));
        email.Data!.Subject.Should().Be("For Maya");
        email.Data.Html.Should().Contain($"href=\"{PortalUrl}\"").And.Contain("[claim_number]");

        var consent = await Content(luis, s => s.PreviewAsync(new ContentPreviewRequest(ContentTypes.Consents, "A & B\n\nSecond", "en"), default));
        consent.Data!.Html.Should().Be("<p>A &amp; B</p><p>Second</p>");

        (await Content(luis, s => s.PreviewAsync(new ContentPreviewRequest(ContentTypes.Blocks, "Hi", "xx"), default))).Errors.Should().ContainKey("language");
    }

    private async Task<ServiceResult<T>> Content<T>(FakeCurrentUser user, Func<IContentService, Task<ServiceResult<T>>> act)
    {
        _host.Db.CurrentUser = user;
        await using var context = _host.Db.NewContext();
        var service = new ContentService(
            new ReferenceDataRepository(context), new MergeSourceRepository(context), new EfGridQueryExecutor(), _host.Grid(context), new UnitOfWork(context), user,
            _host.Db.AuditContext, _host.Db.Clock, Options.Create(new AppLinkSettings { PortalUrl = PortalUrl, ConsoleUrl = "https://console.example.org" }));
        return await act(service);
    }

    /// <summary>The Published version of a block (claim_next_steps also has a Retired version 1).</summary>
    private Task<Guid> BlockIdAsync(string key, string language) =>
        _host.Query(db => db.ContentBlocks.Where(b => b.Key == key && b.Language == language && b.Status == PublishStatus.Published)
            .Select(b => b.Id).SingleAsync());

    private Task<Guid> AcknowledgmentIdAsync(string code) =>
        _host.Query(db => db.AcknowledgmentTemplates.Where(a => a.Code == code).Select(a => a.Id).SingleAsync());

    private Task<Guid> EmailIdAsync(string code, string language) =>
        _host.Query(db => db.EmailTemplates.Where(e => e.Code == code && e.Language == language).Select(e => e.Id).SingleAsync());
}
