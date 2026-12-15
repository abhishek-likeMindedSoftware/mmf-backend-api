using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Profiles;

/// <summary>Profile templates: versions, publish, retire, scoping, history and preview (03-business-rules.md section 2.1).</summary>
public sealed class ProfileTemplateServiceTests : IAsyncLifetime
{
    private const string Reason = "Fall 2027 profile approved by the program office.";

    private readonly ProfileTestHost _host = new();

    public Task InitializeAsync() => _host.SeedAsync();

    public Task DisposeAsync()
    {
        _host.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Staff_see_every_template_with_counts()
    {
        var result = await _host.Templates(ProfileTestHost.Analyst(), s => s.GetTemplatesAsync(new GridQuery(), default));

        result.Success.Should().BeTrue();
        result.Data!.Items.Select(t => (t.Code, t.Version)).Should().BeEquivalentTo(
            [("student_profile", 1), ("student_profile", 2), ("guardian_details", 1), ("umass_lowell_claim", 1), ("claim_questions", 1)]);
        var published = result.Data.Items.Single(t => t.Code == "student_profile" && t.Version == 1);
        published.SectionCount.Should().Be(5, "the four placed sections and the siblings sub-section count, as in the mock");
        published.PublishedBy.Should().Be("erin.walsh@example.org");
    }

    [Fact]
    public async Task A_college_user_sees_only_its_published_claim_questions()
    {
        var lowell = ProfileTestHost.College(await _host.InstitutionIdAsync("UML"));
        var salem = ProfileTestHost.College(await _host.InstitutionIdAsync("SSU"));
        var studentProfile = await _host.TemplateIdAsync("student_profile", 1);
        var claim = await _host.TemplateIdAsync("umass_lowell_claim", 1);

        (await _host.Templates(lowell, s => s.GetTemplatesAsync(new GridQuery(), default))).Data!.Items.Select(t => t.Code).Should().Equal("umass_lowell_claim");
        (await _host.Templates(salem, s => s.GetTemplatesAsync(new GridQuery(), default))).Data!.Items.Should().BeEmpty();
        (await _host.Templates(lowell, s => s.GetTemplateAsync(studentProfile, default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Templates(salem, s => s.GetTemplateAsync(claim, default))).Kind.Should().Be(ServiceResultKind.NotFound);

        var detail = await _host.Templates(lowell, s => s.GetTemplateAsync(claim, default));
        detail.Success.Should().BeTrue();
        detail.Data!.Actions.Should().OnlyContain(a => !a.Allowed);
    }

    [Fact]
    public async Task A_college_user_never_previews_with_a_student()
    {
        var lowell = ProfileTestHost.College(await _host.InstitutionIdAsync("UML"));
        var claim = await _host.TemplateIdAsync("umass_lowell_claim", 1);
        var maya = await MayaIdAsync();

        (await _host.Templates(lowell, s => s.PreviewAsync(claim, maya, null, default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Templates(lowell, s => s.PreviewAsync(claim, null, null, default))).Success.Should().BeTrue();
    }

    [Fact]
    public async Task Creates_a_draft_version_one()
    {
        var contact = await _host.SectionIdAsync("contact");
        var request = new SaveProfileTemplateRequest
        {
            Code = "transfer_profile",
            Name = "Transfer profile",
            Purpose = ProfileTemplatePurpose.Profile,
            Audience = ProfileAudience.Student,
            TermCode = "FA2027",
            SectionIds = [contact],
        };

        var result = await _host.Templates(ProfileTestHost.Administrator(RoleConstants.SuperAdministrator), s => s.CreateAsync(request, default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Status.Should().Be(PublishStatus.Draft);
        result.Data.Version.Should().Be(1);
        result.Data.TermCode.Should().Be("FA2027");
        result.Data.Sections.Should().ContainSingle(p => p.SectionId == contact);
        result.Data.Actions.Should().Contain(a => a.Action == "Publish" && a.Allowed);
    }

    [Theory]
    [InlineData("student_profile", ProfileErrorCodes.TemplateCodeTaken)]
    [InlineData("Not A Code", ErrorCodes.ValidationFailed)]
    public async Task Refuses_a_taken_or_badly_formed_code(string code, string errorCode)
    {
        var request = new SaveProfileTemplateRequest
        {
            Code = code,
            Name = "Another profile",
            Purpose = ProfileTemplatePurpose.Profile,
            Audience = ProfileAudience.Student,
        };

        var result = await _host.Templates(ProfileTestHost.Administrator(), s => s.CreateAsync(request, default));

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be(errorCode);
    }

    [Fact]
    public async Task Only_a_draft_can_change()
    {
        var published = await _host.TemplateIdAsync("student_profile", 1);
        var request = new SaveProfileTemplateRequest
        {
            Code = "student_profile",
            Name = "Renamed",
            Purpose = ProfileTemplatePurpose.Profile,
            Audience = ProfileAudience.Student,
        };

        var result = await _host.Templates(ProfileTestHost.Administrator(), s => s.UpdateAsync(published, request, default));

        result.Kind.Should().Be(ServiceResultKind.Conflict);
        result.ErrorCode.Should().Be(ProfileErrorCodes.TemplateNotDraft);
    }

    [Fact]
    public async Task A_new_version_copies_the_placements_and_one_draft_per_code()
    {
        var studentProfile = await _host.TemplateIdAsync("student_profile", 1);
        var guardian = await _host.TemplateIdAsync("guardian_details", 1);

        var exists = await _host.Templates(ProfileTestHost.Administrator(), s => s.NewVersionAsync(studentProfile, default));
        exists.ErrorCode.Should().Be(ProfileErrorCodes.TemplateDraftExists);

        var draft = await _host.Templates(ProfileTestHost.Administrator(), s => s.NewVersionAsync(guardian, default));
        draft.Success.Should().BeTrue(draft.Message);
        draft.Data!.Version.Should().Be(2);
        draft.Data.Status.Should().Be(PublishStatus.Draft);
        draft.Data.Sections.Select(p => p.SectionId).Should().Equal(await _host.SectionIdAsync("guardian_contact"));

        var again = await _host.Templates(ProfileTestHost.Administrator(), s => s.NewVersionAsync(guardian, default));
        again.ErrorCode.Should().Be(ProfileErrorCodes.TemplateDraftExists);
    }

    [Fact]
    public async Task Publishing_retires_the_published_version_of_the_same_scope_with_the_reason()
    {
        var v1 = await _host.TemplateIdAsync("student_profile", 1);
        var v2 = await _host.TemplateIdAsync("student_profile", 2);

        var result = await _host.Templates(ProfileTestHost.Administrator(), s => s.PublishAsync(v2, new ReasonRequest(Reason), default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Status.Should().Be(PublishStatus.Published);
        result.Data.PublishedBy.Should().Be("erin.walsh@example.org");
        (await _host.Query(db => db.ProfileTemplates.Where(t => t.Id == v1).Select(t => t.Status).SingleAsync())).Should().Be(PublishStatus.Retired);

        var audited = await _host.Query(db => db.AuditLogs.Where(a => a.Reason == Reason).Select(a => a.EntityId).Distinct().ToListAsync());
        audited.Should().Contain([v1, v2]);

        var history = await _host.Templates(ProfileTestHost.Analyst(), s => s.GetHistoryAsync(v1, default));
        history.Success.Should().BeTrue();
        history.Data!.Should().Contain(e => e.EntityId == v2 && e.Reason == Reason);
        history.Data.Select(e => e.OccurredAt).Should().BeInDescendingOrder();
        history.Data.Count.Should().BeLessThanOrEqualTo(200);
    }

    [Fact]
    public async Task Publishing_needs_a_draft_and_a_reason()
    {
        var published = await _host.TemplateIdAsync("student_profile", 1);
        var draft = await _host.TemplateIdAsync("student_profile", 2);

        (await _host.Templates(ProfileTestHost.Administrator(), s => s.PublishAsync(published, new ReasonRequest(Reason), default)))
            .ErrorCode.Should().Be(ProfileErrorCodes.TemplateNotDraft);
        (await _host.Templates(ProfileTestHost.Administrator(), s => s.PublishAsync(draft, new ReasonRequest("short"), default)))
            .ErrorCode.Should().Be(ErrorCodes.ReasonRequired);
        (await _host.Query(db => db.ProfileTemplates.Where(t => t.Id == draft).Select(t => t.Status).SingleAsync())).Should().Be(PublishStatus.Draft);
    }

    [Fact]
    public async Task An_invalid_draft_lists_its_problems_and_does_not_publish()
    {
        var request = new SaveProfileTemplateRequest
        {
            Code = "empty_profile",
            Name = "Empty profile",
            Purpose = ProfileTemplatePurpose.Profile,
            Audience = ProfileAudience.Guardian,
            TermCode = "FA2027",
        };
        var created = await _host.Templates(ProfileTestHost.Administrator(), s => s.CreateAsync(request, default));
        var id = created.Data!.Id;

        var problems = await _host.Templates(ProfileTestHost.Administrator(), s => s.ValidateAsync(id, default));
        problems.Data!.Select(p => p.Message).Should().Contain("Add at least one section.");

        var publish = await _host.Templates(ProfileTestHost.Administrator(), s => s.PublishAsync(id, new ReasonRequest(Reason), default));
        publish.ErrorCode.Should().Be(ProfileErrorCodes.TemplateInvalid);
        publish.ErrorData.Should().BeOfType<ProfileTemplateProblemsDto>().Which.Errors.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Retiring_keeps_a_default_student_profile()
    {
        var studentProfile = await _host.TemplateIdAsync("student_profile", 1);
        var draft = await _host.TemplateIdAsync("student_profile", 2);
        var guardian = await _host.TemplateIdAsync("guardian_details", 1);

        (await _host.Templates(ProfileTestHost.Administrator(), s => s.RetireAsync(studentProfile, new ReasonRequest(Reason), default)))
            .ErrorCode.Should().Be(ProfileErrorCodes.TemplateLastDefault);
        (await _host.Templates(ProfileTestHost.Administrator(), s => s.RetireAsync(draft, new ReasonRequest(Reason), default)))
            .Kind.Should().Be(ServiceResultKind.Conflict);
        (await _host.Templates(ProfileTestHost.Administrator(), s => s.RetireAsync(guardian, new ReasonRequest(""), default)))
            .ErrorCode.Should().Be(ErrorCodes.ReasonRequired);

        var retired = await _host.Templates(ProfileTestHost.Administrator(), s => s.RetireAsync(guardian, new ReasonRequest(Reason), default));
        retired.Success.Should().BeTrue(retired.Message);
        retired.Data!.Status.Should().Be(PublishStatus.Retired);
    }

    [Fact]
    public async Task The_preview_shows_a_students_record_answers_and_rules()
    {
        var studentProfile = await _host.TemplateIdAsync("student_profile", 1);
        var maya = await MayaIdAsync();

        var result = await _host.Templates(ProfileTestHost.Analyst(), s => s.PreviewAsync(studentProfile, maya, "es", default));

        result.Success.Should().BeTrue(result.Message);
        var form = result.Data!;
        form.ReadOnly.Should().BeTrue();
        form.TemplateCode.Should().Be("student_profile");
        form.Facts["student.isUnder18"].Should().Be(true);
        form.Facts["student.graduationYear"].Should().Be(2027);
        form.Facts.Keys.Should().NotContain(k => k.StartsWith("answer:"));

        var identity = form.Sections.Single(s => s.Key == "identity");
        var firstName = identity.Questions.Single(q => q.Key == "first_name");
        firstName.Value.Should().Be("Maya");
        firstName.BoundField.Should().Be("Student.FirstName");
        firstName.SourceLabel.Should().NotBeNullOrEmpty();

        var about = form.Sections.Single(s => s.Key == "about_you");
        about.Questions.Single(q => q.Key == "first_generation").Value.Should().Be(true);
        about.Questions.Single(q => q.Key == "support_needs").DisplayValue.Should().Be("Tutoring");
        var siblings = about.SubSections.Single(s => s.Key == "siblings_in_college");
        siblings.Entries.Should().ContainSingle().Which.Values["sibling_college"].Should().Be("UMass Lowell");

        form.CompletenessPercent.Should().BeInRange(0, 100);
        form.MissingRequired.Should().NotContain(m => m.QuestionKey == "first_generation" || m.QuestionKey == "sibling_college");
    }

    [Fact]
    public async Task The_preview_without_a_student_is_empty()
    {
        var studentProfile = await _host.TemplateIdAsync("student_profile", 1);

        var result = await _host.Templates(ProfileTestHost.Analyst(), s => s.PreviewAsync(studentProfile, null, null, default));

        result.Success.Should().BeTrue();
        result.Data!.Sections.SelectMany(s => s.Questions).Should().OnlyContain(q => q.Value == null);
        (await _host.Templates(ProfileTestHost.Analyst(), s => s.PreviewAsync(studentProfile, Guid.NewGuid(), null, default)))
            .Kind.Should().Be(ServiceResultKind.NotFound);
    }

    private Task<Guid> MayaIdAsync() =>
        _host.Query(db => db.Students.Where(s => s.Sasid == Infrastructure.Seeding.StudentSeed.MayaSasid).Select(s => s.Id).SingleAsync());
}
