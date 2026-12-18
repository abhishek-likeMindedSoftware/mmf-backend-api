using System.Text;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.DocumentTemplates;
using MyMassFuture.Application.Models.Merge;
using MyMassFuture.Application.Services.DocumentTemplates;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.DocumentTemplates;
using MyMassFuture.Shared.Enums;
using MyMassFuture.TestSupport;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>
/// DOCX document templates (DHE_CONSOLE_PLAN.md section 8.3, MASTER_PLAN.md section 10.1) over the seeded Published v1 of each
/// code and language, with a fake renderer: a test "DOCX" is the ZIP signature followed by its text.
/// </summary>
public sealed class DocumentTemplateServiceTests : IDisposable
{
    private readonly OperationsTestHost _host = new();
    private readonly FakeDocumentRenderer _renderer = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task The_seed_publishes_version_1_of_every_code_in_English_and_Spanish()
    {
        await _host.SeedAsync();
        var readOnly = await _host.ReadOnlyAsync();

        var list = await _host.DocumentTemplates(readOnly, _renderer, s => s.GetTemplatesAsync(default));

        list.Success.Should().BeTrue(list.Message);
        list.Data!.Should().HaveCount(6).And.OnlyContain(t => t.Version == 1 && t.Status == PublishStatus.Published && t.UnknownPlaceholders.Count == 0);
        list.Data.Select(t => (t.Code, t.Language)).Should().BeEquivalentTo(
            DocumentTemplateCodes.All.SelectMany(c => new[] { (c, "en"), (c, "es") }));
        list.Data.Should().OnlyContain(t => t.Actions.Single(a => a.Action == DocumentTemplateService.ActionPublish).Allowed == false);
    }

    [Fact]
    public async Task Upload_refuses_other_files_unreadable_files_and_large_files()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();

        (await Upload(erin, "letter.pdf", Docx("[Claim Number]"))).ErrorCode.Should().Be(DocumentTemplateErrorCodes.NotDocx);
        (await Upload(erin, "letter.docx", Encoding.UTF8.GetBytes("plain text, not a ZIP"))).ErrorCode.Should().Be(DocumentTemplateErrorCodes.NotDocx);

        _renderer.FailExtract = true;
        (await Upload(erin, "letter.docx", Docx("[Claim Number]"))).ErrorCode.Should().Be(DocumentTemplateErrorCodes.NotDocx);
        _renderer.FailExtract = false;

        var tooLarge = await _host.DocumentTemplates(erin, _renderer, s => s.UploadAsync(
            new DocumentTemplateUpload("letter.docx", DocumentTemplateService.MaxBytes + 1, DocumentTemplateCodes.ClaimReceipt, "en", "Claim receipt",
                new MemoryStream(Docx("x"))), default));
        tooLarge.ErrorCode.Should().Be(DocumentTemplateErrorCodes.TooLarge);

        // A stream longer than its declared length is refused as well.
        var oversized = new byte[DocumentTemplateService.MaxBytes + 1];
        Docx("x").CopyTo(oversized, 0);
        var lying = await _host.DocumentTemplates(erin, _renderer, s => s.UploadAsync(
            new DocumentTemplateUpload("letter.docx", 100, DocumentTemplateCodes.ClaimReceipt, "en", "Claim receipt", new MemoryStream(oversized)), default));
        lying.ErrorCode.Should().Be(DocumentTemplateErrorCodes.TooLarge);
        (await _host.Query(db => db.DocumentTemplates.CountAsync())).Should().Be(6);
    }

    [Fact]
    public async Task Upload_checks_the_code_language_and_title()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();

        var result = await Upload(erin, "letter.docx", Docx("[Claim Number]"), code: "report_card", language: "xx", title: " ");

        result.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        result.Errors!.Keys.Should().BeEquivalentTo("code", "language", "title");
    }

    [Fact]
    public async Task Upload_creates_a_draft_listing_unknown_placeholders_and_publish_is_blocked()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();

        var uploaded = await Upload(erin, "receipt v2.docx", Docx("Claim [ Claim  Number ] for [Favorite Color] and [ ] box"));

        uploaded.Success.Should().BeTrue(uploaded.Message);
        uploaded.Data!.Should().BeEquivalentTo(new
        {
            Code = DocumentTemplateCodes.ClaimReceipt,
            Language = "en",
            Version = 2,
            Status = PublishStatus.Draft,
            FileName = "receipt v2.docx",
            UploadedBy = "Erin Walsh",
        });
        uploaded.Data.UnknownPlaceholders.Should().Equal("[Favorite Color]");
        var publishAction = uploaded.Data.Actions.Single(a => a.Action == DocumentTemplateService.ActionPublish);
        publishAction.Allowed.Should().BeFalse();
        publishAction.Reason.Should().Contain("[Favorite Color]");

        var publish = await _host.DocumentTemplates(erin, _renderer, s => s.PublishAsync(uploaded.Data.Id, default));

        publish.Kind.Should().Be(ServiceResultKind.Invalid);
        publish.ErrorCode.Should().Be(DocumentTemplateErrorCodes.UnknownPlaceholder);
        publish.ErrorData.Should().BeEquivalentTo(new { unknownPlaceholders = new[] { "[Favorite Color]" } });
        (await StatusOfAsync(DocumentTemplateCodes.ClaimReceipt, "en", 1)).Should().Be(PublishStatus.Published);
    }

    [Fact]
    public async Task A_second_upload_replaces_the_draft_and_keeps_its_version()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();

        var first = await Upload(erin, "first.docx", Docx("[Claim Number]"));
        var second = await Upload(erin, "second.docx", Docx("[Claim Number] [Institution]"));

        second.Data!.Version.Should().Be(first.Data!.Version);
        var drafts = await _host.Query(db => db.DocumentTemplates
            .Where(t => t.Code == DocumentTemplateCodes.ClaimReceipt && t.Language == "en" && t.Status == PublishStatus.Draft).ToListAsync());
        drafts.Should().ContainSingle().Which.FileName.Should().Be("second.docx");
        (await _host.Query(db => db.DocumentTemplates.IgnoreQueryFilters().SingleAsync(t => t.Id == first.Data.Id))).IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task Publish_retires_the_previous_version_of_the_same_code_and_language()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var uploaded = await Upload(erin, "receipt.docx", Docx("[Student Preferred Name], your claim [Claim Number] is in."));

        var published = await _host.DocumentTemplates(erin, _renderer, s => s.PublishAsync(uploaded.Data!.Id, default));

        published.Success.Should().BeTrue(published.Message);
        published.Data!.Should().BeEquivalentTo(new { Version = 2, Status = PublishStatus.Published, PublishedBy = "Erin Walsh" });
        published.Data.PublishedAt.Should().Be(_host.Db.Clock.UtcNow);
        (await StatusOfAsync(DocumentTemplateCodes.ClaimReceipt, "en", 1)).Should().Be(PublishStatus.Retired);
        (await StatusOfAsync(DocumentTemplateCodes.ClaimReceipt, "es", 1)).Should().Be(PublishStatus.Published);
    }

    [Fact]
    public async Task Only_a_draft_can_be_published()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var v1 = await IdOfAsync(DocumentTemplateCodes.OfferLetter, "en", 1);

        var result = await _host.DocumentTemplates(erin, _renderer, s => s.PublishAsync(v1, default));

        result.Kind.Should().Be(ServiceResultKind.Conflict);
        result.ErrorCode.Should().Be(DocumentTemplateErrorCodes.NotDraft);
        (await _host.DocumentTemplates(erin, _renderer, s => s.PublishAsync(Guid.NewGuid(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
    }

    [Fact]
    public async Task Analysts_and_read_only_staff_read_but_cannot_upload_or_publish()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var readOnly = await _host.ReadOnlyAsync();
        var v1 = await IdOfAsync(DocumentTemplateCodes.ClaimReceipt, "en", 1);

        (await Upload(luis, "letter.docx", Docx("[Claim Number]"))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.DocumentTemplates(luis, _renderer, s => s.PublishAsync(v1, default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.DocumentTemplates(readOnly, _renderer, s => s.GetFileAsync(v1, default))).Data!.ContentType
            .Should().Be(DocumentTemplateService.DocxContentType);
        (await _host.DocumentTemplates(readOnly, _renderer, s => s.GetMergeFieldsAsync(default))).Success.Should().BeTrue();
    }

    [Fact]
    public async Task Preview_fills_the_template_with_Mayas_seeded_data()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var v1 = await IdOfAsync(DocumentTemplateCodes.OfferLetter, "en", 1);

        var preview = await _host.DocumentTemplates(luis, _renderer, s => s.GetPreviewAsync(v1, default));

        preview.Success.Should().BeTrue(preview.Message);
        preview.Data!.ContentType.Should().Be(DocumentTemplateService.PdfContentType);
        preview.Data.FileName.Should().Be("offer_letter-en-v1-preview.pdf");
        var values = _renderer.LastValues!;
        values["Student Full Name"].Should().StartWith("Maya").And.EndWith("Santos");
        values["Estimated Net Cost"].Should().MatchRegex(@"^\$[\d,]+ \((estimate|sample figure)\)$");
        values.Keys.Should().BeEquivalentTo(DocumentMergeFields.For(DocumentTemplateCodes.OfferLetter).Select(f => f.Name));
    }

    [Fact]
    public async Task A_Spanish_template_is_filled_with_Spanish_dates_and_labels()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var v1 = await IdOfAsync(DocumentTemplateCodes.OfferLetter, "es", 1);

        var preview = await _host.DocumentTemplates(luis, _renderer, s => s.GetPreviewAsync(v1, default));

        preview.Success.Should().BeTrue(preview.Message);
        var values = _renderer.LastValues!;
        values["Estimated Net Cost"].Should().MatchRegex(@"^\$[\d,]+ \((estimado|cifra de ejemplo)\)$");
        values["Claim Deadline ET"].Should().MatchRegex(@"^\d{1,2} de [a-záéíóúñ]+ de \d{4}, .+ ET$");
        values["Offer Type"].Should().BeOneOf("Admisión directa", "Se requiere un paso adicional");
    }

    [Fact]
    public void Merge_values_follow_the_template_language_with_English_as_the_fallback()
    {
        // 7:15 PM UTC on May 1, 2027 is 3:15 PM Eastern Daylight Time.
        var utc = new DateTime(2027, 5, 1, 19, 15, 0, DateTimeKind.Utc);

        DocumentMergeFields.EasternText(utc, "en").Should().Be("May 1, 2027 at 3:15 PM ET");
        DocumentMergeFields.EasternText(utc, "es").Should().StartWith("1 de mayo de 2027, 3:15").And.EndWith(" ET");
        DocumentMergeFields.EasternText(utc, "pt").Should().Be("May 1, 2027 at 3:15 PM ET");
        DocumentMergeFields.MoneyText(17200, isSampleFigure: false, "es").Should().Be("$17,200 (estimado)");
        DocumentMergeFields.MoneyText(17200, isSampleFigure: true, "es").Should().Be("$17,200 (cifra de ejemplo)");
        DocumentMergeFields.MoneyText(17200, isSampleFigure: true).Should().Be("$17,200 (sample figure)");
    }

    [Fact]
    public void Mailing_address_is_written_as_on_an_envelope_and_skips_blank_parts()
    {
        DocumentMergeFields.AddressText(new MergeAddress("12 Main Street", "Apt 4", "Salem", "MA", "01970"))
            .Should().Be("12 Main Street\nApt 4\nSalem, MA 01970");
        DocumentMergeFields.AddressText(new MergeAddress("12 Main Street", " ", "Salem", "MA", "01970"))
            .Should().Be("12 Main Street\nSalem, MA 01970");
        DocumentMergeFields.AddressText(new MergeAddress("", null, "", "", "")).Should().BeNull();
    }

    [Fact]
    public void Claim_receipt_letter_fills_the_address_and_the_merge_fields_inside_the_agreements()
    {
        var claim = new MergeClaim("DA-2027-000123", true, "Quinsigamond Community College", null, "Fall 2027", null, null, null, null,
            [new MergeAcceptance("Claiming tells {{institution}} I plan to enroll for {{term}}.", 3)],
            [new MergeAcceptance("As a parent or guardian of {{preferred_name}}, I agree.", 1)]);
        var source = new MergeSource("Maya", null, "Santos", null, null, "1234567890",
            new MergeAddress("12 Main Street", null, "Worcester", "MA", "01606"), null, claim);

        var values = DocumentMergeFields.LetterValues(DocumentTemplateCodes.ClaimReceipt, new DocumentMergeContext(source, "https://portal.test"));

        values["Mailing Address"].Should().Be("12 Main Street\nWorcester, MA 01606");
        values["Acknowledgments"].Should().Be("Claiming tells Quinsigamond Community College I plan to enroll for Fall 2027. (version 3)");
        values["Consents"].Should().Be("As a parent or guardian of Maya, I agree. (version 1)");
        values.Values.Should().NotContain(v => v.Contains("{{", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Preview_reports_a_render_failure()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        _renderer.FailRender = true;

        var result = await _host.DocumentTemplates(luis, _renderer,
            async s => await s.GetPreviewAsync(await IdOfAsync(DocumentTemplateCodes.ClaimReceipt, "es", 1), default));

        result.ErrorCode.Should().Be(DocumentTemplateErrorCodes.RenderFailed);
    }

    [Fact]
    public async Task Merge_fields_list_every_code_with_Mayas_values()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();

        var result = await _host.DocumentTemplates(luis, _renderer, s => s.GetMergeFieldsAsync(default));

        result.Data!.Select(m => m.Code).Should().Equal(DocumentTemplateCodes.All);
        var receipt = result.Data!.Single(m => m.Code == DocumentTemplateCodes.ClaimReceipt).Fields;
        receipt.Should().Contain(new MergeFieldDto("[SASID Last 4]", "The last 4 digits of the student's SASID.", "5678"));
        receipt.Single(f => f.Placeholder == "[Portal Link]").Sample.Should().Be(OperationsTestHost.PortalUrl);
    }

    [Theory]
    [InlineData("Dear [Student Preferred Name], [ Claim   Number ]", new[] { "Claim Number", "Student Preferred Name" })]
    [InlineData("[ ] [x] [1st] [Nested [Name]] [Has \"quote\"]", new[] { "Name", "x" })]
    [InlineData("[claim number] and [Claim Number]", new[] { "claim number" })]
    public void Placeholders_are_found_normalized_and_distinct(string text, string[] expected) =>
        DocumentPlaceholders.NamesIn(text).Should().Equal(expected);

    [Fact]
    public void Unknown_placeholders_ignore_case()
    {
        DocumentMergeFields.Unknown(DocumentTemplateCodes.WithdrawalConfirmation, ["claim number", "Reason", "Offer Type"]).Should().Equal("Offer Type");
    }

    private Task<ServiceResult<DocumentTemplateDto>> Upload(
        Fakes.FakeCurrentUser user, string fileName, byte[] content, string code = DocumentTemplateCodes.ClaimReceipt, string language = "en",
        string title = "Claim receipt") =>
        _host.DocumentTemplates(user, _renderer, s => s.UploadAsync(
            new DocumentTemplateUpload(fileName, content.Length, code, language, title, new MemoryStream(content)), default));

    private Task<PublishStatus> StatusOfAsync(string code, string language, int version) =>
        _host.Query(db => db.DocumentTemplates.Where(t => t.Code == code && t.Language == language && t.Version == version)
            .Select(t => t.Status).SingleAsync());

    private Task<Guid> IdOfAsync(string code, string language, int version) =>
        _host.Query(db => db.DocumentTemplates.Where(t => t.Code == code && t.Language == language && t.Version == version)
            .Select(t => t.Id).SingleAsync());

    private static byte[] Docx(string text) => FakeDocumentRenderer.Docx(text);
}
