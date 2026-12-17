using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Services.ClaimForms;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.ClaimForms;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>
/// The claim questions every college asks (D-02, D-07): one global form used by default, copy on first edit, a college never edits a
/// global question, another college is a 404, stale drafts are refused, every change is audited, reset to the DHE standard.
/// </summary>
public sealed class ClaimFormServiceTests : IDisposable
{
    private const string Reason = "Added our orientation question.";

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private Task<Guid> InstitutionAsync(string code) => _host.Query(db => db.Institutions.Where(i => i.Code == code).Select(i => i.Id).SingleAsync());

    private async Task<FakeCurrentUser> DanaAsync()
    {
        var dana = await _host.StaffAsync("dana", RoleConstants.InstitutionUser);
        dana.InstitutionId = await _host.Query(db => db.AppUsers.Where(u => u.Id == dana.UserId).Select(u => u.InstitutionId).SingleAsync());
        return dana;
    }

    private async Task<T> As<T>(FakeCurrentUser user, Func<ClaimFormService, Task<T>> act)
    {
        _host.Db.CurrentUser = user;
        await using var context = _host.Db.NewContext();
        var service = new ClaimFormService(new ProfileRepository(context), new UnitOfWork(context), user, _host.Db.AuditContext, _host.Db.Clock);
        return await act(service);
    }

    private static SaveClaimQuestionRequest Question(string label, int? baseVersion = null, bool required = false) =>
        new() { Label = label, FieldType = ProfileFieldType.ShortText, IsRequired = required, BaseVersion = baseVersion };

    [Fact]
    public async Task Every_college_uses_the_global_form_until_it_changes_something()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var salem = await InstitutionAsync("SSU");
        var lowell = await InstitutionAsync("UML");

        var salemForm = await As(erin, s => s.GetAsync(salem, default));
        var lowellForm = await As(erin, s => s.GetAsync(lowell, default));

        salemForm.Data!.UsesStandardForm.Should().BeTrue();
        salemForm.Data.Published!.Code.Should().Be("claim_questions");
        salemForm.Data.Published.Questions.Should().HaveCountGreaterThan(2).And.OnlyContain(q => q.IsShared);
        lowellForm.Data!.UsesStandardForm.Should().BeFalse();
        (await As(erin, s => s.ResolveAsync(salem, default)))!.IsStandard.Should().BeTrue();
    }

    [Fact]
    public async Task The_first_edit_copies_the_global_form_and_leaves_the_global_question_alone()
    {
        await _host.SeedAsync();
        var dana = await DanaAsync();
        var salem = await InstitutionAsync("SSU");
        var global = (await As(dana, s => s.GetAsync(salem, default))).Data!.Published!;
        var first = global.Questions.First();

        var changed = await As(dana, s => s.UpdateQuestionAsync(salem, first.QuestionId,
            new SaveClaimQuestionRequest { Label = "Do you have college credits already?", HelpText = first.HelpText, FieldType = first.FieldType, IsRequired = true, IncludeInDelivery = true }, default));

        changed.Success.Should().BeTrue(changed.Message);
        var draft = changed.Data!.Draft!;
        draft.Status.Should().Be(PublishStatus.Draft);
        draft.Questions.Should().HaveCount(global.Questions.Count);
        var mine = draft.Questions.Single(q => q.Label == "Do you have college credits already?");
        mine.IsShared.Should().BeFalse();
        mine.QuestionKey.Should().EndWith("__ssu");
        changed.Data.UsesStandardForm.Should().BeTrue("nothing is published for the college yet");
        (await _host.Query(db => db.ProfileQuestions.Where(q => q.Id == first.QuestionId).Select(q => q.Label).SingleAsync())).Should().Be(first.Label);
    }

    [Fact]
    public async Task Publishing_gives_the_college_its_own_form_and_resolution_follows()
    {
        await _host.SeedAsync();
        var dana = await DanaAsync();
        var salem = await InstitutionAsync("SSU");

        var added = await As(dana, s => s.AddQuestionAsync(salem, Question("Which orientation date works for you?", required: true), default));
        var published = await As(dana, s => s.PublishAsync(salem, new ReasonRequest(Reason), added.Data!.Draft!.Version, default));

        published.Success.Should().BeTrue(published.Message);
        published.Data!.UsesStandardForm.Should().BeFalse();
        published.Data.Draft.Should().BeNull();
        published.Data.Published!.Questions.Should().Contain(q => q.Label == "Which orientation date works for you?" && q.IsRequired);
        var choice = await As(dana, s => s.ResolveAsync(salem, default));
        choice!.IsStandard.Should().BeFalse();
        choice.TemplateId.Should().Be(published.Data.Published.TemplateId);
        var other = await _host.Query(db => db.Institutions.Where(i => i.Code != "SSU" && i.Code != "UML").Select(i => i.Id).FirstAsync());
        (await As(await _host.ErinAsync(), s => s.ResolveAsync(other, default)))!.IsStandard.Should().BeTrue("other colleges still use the standard form");
    }

    [Fact]
    public async Task A_college_cannot_reach_another_colleges_form()
    {
        await _host.SeedAsync();
        var dana = await DanaAsync();
        var lowell = await InstitutionAsync("UML");

        (await As(dana, s => s.GetAsync(lowell, default))).ErrorCode.Should().Be(ErrorCodes.NotFound);
        (await As(dana, s => s.CustomizeAsync(lowell, default))).Success.Should().BeFalse();
        (await As(dana, s => s.AddQuestionAsync(lowell, Question("Not mine to add"), default))).ErrorCode.Should().Be(ErrorCodes.NotFound);
        (await As(dana, s => s.GetHistoryAsync(lowell, default))).Success.Should().BeFalse();
    }

    [Fact]
    public async Task Read_only_staff_can_look_but_not_change()
    {
        await _host.SeedAsync();
        var readOnly = await _host.ReadOnlyAsync();
        var salem = await InstitutionAsync("SSU");

        (await As(readOnly, s => s.GetAsync(salem, default))).Success.Should().BeTrue();
        (await As(readOnly, s => s.CustomizeAsync(salem, default))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task A_draft_that_moved_on_is_refused_with_a_clear_message()
    {
        await _host.SeedAsync();
        var dana = await DanaAsync();
        var erin = await _host.ErinAsync();
        var salem = await InstitutionAsync("SSU");
        var opened = await As(dana, s => s.CustomizeAsync(salem, default));
        var seen = opened.Data!.Draft!.Version;

        await As(erin, s => s.DiscardDraftAsync(salem, default));
        await As(erin, s => s.CustomizeAsync(salem, default));
        var stale = await As(dana, s => s.AddQuestionAsync(salem, Question("A late idea", seen), default));

        stale.Success.Should().BeFalse();
        stale.ErrorCode.Should().Be(ClaimFormService.OutOfDate);
        stale.Message.Should().Contain("changed while you were editing");
    }

    [Fact]
    public async Task Both_the_college_and_DHE_edit_the_same_form_and_every_change_is_in_the_history()
    {
        await _host.SeedAsync();
        var dana = await DanaAsync();
        var erin = await _host.ErinAsync();
        var salem = await InstitutionAsync("SSU");

        await As(dana, s => s.AddQuestionAsync(salem, Question("Which orientation date works for you?"), default));
        await As(erin, s => s.AddQuestionAsync(salem, Question("Do you need a parking pass?"), default));
        var published = await As(erin, s => s.PublishAsync(salem, new ReasonRequest("Published the college's questions."), null, default));
        var history = await As(dana, s => s.GetHistoryAsync(salem, default));

        published.Data!.Published!.Questions.Select(q => q.Label).Should().Contain(["Which orientation date works for you?", "Do you need a parking pass?"]);
        history.Success.Should().BeTrue(history.Message);
        history.Data!.Should().NotBeEmpty();
        history.Data.Select(h => h.ActorId).Distinct().Should().HaveCountGreaterThanOrEqualTo(2, "Dana and Erin both made changes");
        history.Data.Should().Contain(h => h.Reason != null && h.Reason.Contains("orientation"));
    }

    [Fact]
    public async Task Reset_to_the_standard_form_retires_the_colleges_form_and_needs_a_reason()
    {
        await _host.SeedAsync();
        var dana = await DanaAsync();
        var salem = await InstitutionAsync("SSU");
        var added = await As(dana, s => s.AddQuestionAsync(salem, Question("Which orientation date works for you?"), default));
        await As(dana, s => s.PublishAsync(salem, new ReasonRequest(Reason), added.Data!.Draft!.Version, default));

        (await As(dana, s => s.ResetToStandardAsync(salem, new ReasonRequest("short"), default))).ErrorCode.Should().Be(ErrorCodes.ReasonRequired);
        var reset = await As(dana, s => s.ResetToStandardAsync(salem, new ReasonRequest("Back to the DHE standard questions."), default));

        reset.Success.Should().BeTrue(reset.Message);
        reset.Data!.UsesStandardForm.Should().BeTrue();
        (await As(dana, s => s.ResolveAsync(salem, default)))!.IsStandard.Should().BeTrue();
        (await As(dana, s => s.ResetToStandardAsync(salem, new ReasonRequest("Back to the DHE standard questions."), default))).ErrorCode.Should().Be(ClaimFormService.NoOwnForm);
    }

    [Fact]
    public async Task Question_text_and_the_answer_type_are_checked_and_removing_hides_the_question()
    {
        await _host.SeedAsync();
        var dana = await DanaAsync();
        var salem = await InstitutionAsync("SSU");

        (await As(dana, s => s.AddQuestionAsync(salem, Question("Hi"), default))).Success.Should().BeFalse();
        (await As(dana, s => s.AddQuestionAsync(salem, new SaveClaimQuestionRequest { Label = "Pick a thing", FieldType = ProfileFieldType.SingleChoice }, default))).Success.Should().BeFalse();
        (await As(dana, s => s.AddQuestionAsync(salem, new SaveClaimQuestionRequest { Label = "Sign here", FieldType = ProfileFieldType.Signature }, default))).Success.Should().BeFalse();

        var form = (await As(dana, s => s.CustomizeAsync(salem, default))).Data!;
        var target = form.Draft!.Questions.Last();
        var removed = await As(dana, s => s.RemoveQuestionAsync(salem, target.QuestionId, new ClaimFormNoteRequest("Not needed this year", null), default));

        removed.Data!.Draft!.Questions.Single(q => q.QuestionId == target.QuestionId).IsActive.Should().BeFalse();
        removed.Data.Published!.Questions.Single(q => q.QuestionId == target.QuestionId).IsActive.Should().BeTrue("the published form is never changed under a student");
    }

    [Fact]
    public async Task Staff_open_the_DHE_standard_form_first_and_a_college_user_never_does()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var dana = await DanaAsync();

        var staffList = (await As(erin, s => s.ListAsync(default))).Data!;
        var collegeList = (await As(dana, s => s.ListAsync(default))).Data!;

        staffList[0].InstitutionId.Should().Be(ClaimFormIds.Standard);
        staffList[0].UsesStandardForm.Should().BeFalse();
        staffList.Skip(1).Should().OnlyContain(row => row.InstitutionId != ClaimFormIds.Standard);
        collegeList.Should().ContainSingle().Which.InstitutionId.Should().NotBe(ClaimFormIds.Standard);
        (await As(dana, s => s.GetAsync(ClaimFormIds.Standard, default))).ErrorCode.Should().Be(ErrorCodes.NotFound);
        (await As(erin, s => s.GetAsync(ClaimFormIds.Standard, default))).Data!.Published!.Code.Should().Be("claim_questions");
    }

    [Fact]
    public async Task A_published_change_to_the_standard_reaches_colleges_without_their_own_form_only()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var salem = await InstitutionAsync("SSU");
        var lowell = await InstitutionAsync("UML");
        var before = (await As(erin, s => s.GetAsync(ClaimFormIds.Standard, default))).Data!.Published!;

        var added = await As(erin, s => s.AddQuestionAsync(ClaimFormIds.Standard, Question("Do you need a parking permit?"), default));
        added.Success.Should().BeTrue(added.Message);
        var draft = added.Data!.Draft!;
        draft.Version.Should().Be(before.Version + 1);

        // Until it is published, colleges still see the live standard form.
        (await As(erin, s => s.GetAsync(salem, default))).Data!.Published!.Questions.Should().NotContain(q => q.Label == "Do you need a parking permit?");

        var published = await As(erin, s => s.PublishAsync(ClaimFormIds.Standard, new ReasonRequest(Reason), draft.Version, default));
        published.Success.Should().BeTrue(published.Message);
        published.Data!.Published!.Version.Should().Be(draft.Version);
        published.Data.Draft.Should().BeNull();

        (await As(erin, s => s.GetAsync(salem, default))).Data!.Published!.Questions.Should().Contain(q => q.Label == "Do you need a parking permit?");
        (await As(erin, s => s.GetAsync(lowell, default))).Data!.Published!.Questions.Should().NotContain(q => q.Label == "Do you need a parking permit?");
    }

    [Fact]
    public async Task Only_a_program_administrator_changes_the_standard_and_it_cannot_be_reset()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var erin = await _host.ErinAsync();
        var dana = await DanaAsync();

        (await As(luis, s => s.CustomizeAsync(ClaimFormIds.Standard, default))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
        (await As(dana, s => s.CustomizeAsync(ClaimFormIds.Standard, default))).ErrorCode.Should().Be(ErrorCodes.NotFound);
        (await As(erin, s => s.ResetToStandardAsync(ClaimFormIds.Standard, new ReasonRequest(Reason), default))).ErrorCode
            .Should().Be(ClaimFormService.NoOwnForm);
        (await As(luis, s => s.GetAsync(ClaimFormIds.Standard, default))).Data!.CanEdit.Should().BeFalse();
    }
}
