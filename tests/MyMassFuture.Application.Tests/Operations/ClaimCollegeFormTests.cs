using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Services.ClaimForms;
using MyMassFuture.Application.Services.Claims;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.ClaimForms;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>The college's own questions inside a claim: the extra step, what the server shows and requires, saving, and the frozen version.</summary>
public sealed class ClaimCollegeFormTests : IDisposable
{
    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private static readonly DateTime WindowOpen = new(2027, 2, 1, 15, 0, 0, DateTimeKind.Utc);

    private static Dictionary<string, JsonElement> Values(params (string Key, object Value)[] pairs) =>
        pairs.ToDictionary(p => p.Key, p => JsonSerializer.SerializeToElement(p.Value));

    private static ClaimFormValuesRequest Request(params (string Key, object Value)[] pairs) => new() { Values = Values(pairs) };

    private async Task<Guid> MayaAsync()
    {
        var account = await _host.StudentAccountAsync("maya");
        return await _host.Query(db => db.Students.Where(s => s.UserId == account.UserId).Select(s => s.Id).SingleAsync());
    }

    private Task<Guid> SalemAsync() => _host.Query(db => db.Institutions.Where(i => i.Code == "SSU").Select(i => i.Id).SingleAsync());

    private async Task<T> AsStudent<T>(Guid studentId, Func<ClaimService, ClaimCollegeFormService, Task<T>> act)
    {
        var user = FakeCurrentUser.Student(studentId);
        _host.Db.CurrentUser = user;
        ((FakeClock)_host.Db.Clock).UtcNow = WindowOpen;
        await using var context = _host.Db.NewContext();
        return await act(ClaimServices.Claims(context, user, _host.Db.Clock, _host.Db.AuditContext), ClaimServices.CollegeForm(context, user, _host.Db.Clock));
    }

    private async Task<ClaimDto> StartSalemAsync(Guid studentId)
    {
        var result = await AsStudent(studentId, (c, _) => c.StartAsync(new StartClaimRequest("salem-state"), default));
        result.Success.Should().BeTrue(result.Message);
        return result.Data!;
    }

    [Fact]
    public async Task A_college_with_questions_adds_a_step_before_the_agreements_that_stays_open_until_saved()
    {
        await _host.SeedAsync();
        var maya = await MayaAsync();
        var claim = await StartSalemAsync(maya);

        var review = (await AsStudent(maya, (c, _) => c.ReviewAsync(claim.ClaimNumber, default))).Data!;

        review.Claim.HasCollegeQuestions.Should().BeTrue();
        review.Steps.Select(s => s.Key).Should().Equal("profile", "program", "housing", "contact", "college", "agreements");
        review.Steps.Single(s => s.Key == "college").Title.Should().Be("Questions from Salem State");
        review.Steps.Single(s => s.Key == "college").Valid.Should().BeFalse();
    }

    [Fact]
    public async Task The_form_comes_from_the_frozen_template_and_the_server_hides_the_follow_up_question()
    {
        await _host.SeedAsync();
        var maya = await MayaAsync();
        var claim = await StartSalemAsync(maya);

        var form = (await AsStudent(maya, (_, f) => f.GetAsync(claim.ClaimNumber, null, default))).Data!;
        var no = (await AsStudent(maya, (_, f) => f.EvaluateAsync(claim.ClaimNumber, Request(("claim_credits", false)), default))).Data!;
        var yes = (await AsStudent(maya, (_, f) => f.EvaluateAsync(claim.ClaimNumber, Request(("claim_credits", true)), default))).Data!;

        form.TemplateCode.Should().Be("claim_questions");
        form.ReadOnly.Should().BeFalse();
        form.Sections.SelectMany(s => s.Questions).Select(q => q.Key).Should().Contain(["claim_credits", "claim_credits_where"]);
        no.HiddenQuestions.Should().Contain("claim_credits_where");
        yes.HiddenQuestions.Should().NotContain("claim_credits_where");
    }

    [Fact]
    public async Task Saving_stores_the_answers_on_the_claim_not_the_profile_and_completes_the_step()
    {
        await _host.SeedAsync();
        var maya = await MayaAsync();
        var claim = await StartSalemAsync(maya);

        var saved = await AsStudent(maya, (_, f) => f.SaveAsync(claim.ClaimNumber, Request(("claim_credits", true), ("claim_credits_where", "Dual enrollment at MassBay"), ("claim_note", "Hello")), default));

        saved.Success.Should().BeTrue(saved.Message);
        var claimId = await _host.Query(db => db.Claims.Where(c => c.ClaimNumber == claim.ClaimNumber).Select(c => c.Id).SingleAsync());
        var answers = await _host.Query(db => db.ProfileAnswers.Where(a => a.ClaimId == claimId).Select(a => new { a.Question.QuestionKey, a.ValueText, a.ValueBool }).ToListAsync());
        answers.Should().Contain(a => a.QuestionKey == "claim_credits" && a.ValueBool == true);
        answers.Should().Contain(a => a.QuestionKey == "claim_credits_where" && a.ValueText == "Dual enrollment at MassBay");
        (await _host.Query(db => db.ProfileAnswers.CountAsync(a => a.StudentId == maya && a.ClaimId == null && a.Question.QuestionKey.StartsWith("claim_")))).Should().Be(0);
        (await _host.Query(db => db.ProfileSubmissions.CountAsync(s => s.ClaimId == claimId && s.Status == ProfileSubmissionStatus.Completed))).Should().Be(1);
        var review = (await AsStudent(maya, (c, _) => c.ReviewAsync(claim.ClaimNumber, default))).Data!;
        review.Steps.Single(s => s.Key == "college").Valid.Should().BeTrue();

        // The form reads the answers back.
        var form = (await AsStudent(maya, (_, f) => f.GetAsync(claim.ClaimNumber, null, default))).Data!;
        form.Sections.SelectMany(s => s.Questions).Single(q => q.Key == "claim_credits_where").Value.Should().Be("Dual enrollment at MassBay");
    }

    [Fact]
    public async Task An_answer_for_a_hidden_question_is_dropped_when_the_student_changes_their_mind()
    {
        await _host.SeedAsync();
        var maya = await MayaAsync();
        var claim = await StartSalemAsync(maya);
        await AsStudent(maya, (_, f) => f.SaveAsync(claim.ClaimNumber, Request(("claim_credits", true), ("claim_credits_where", "Somewhere")), default));

        await AsStudent(maya, (_, f) => f.SaveAsync(claim.ClaimNumber, Request(("claim_credits", false), ("claim_credits_where", "Somewhere")), default));

        var kept = await _host.Query(db => db.ProfileAnswers.Where(a => a.StudentId == maya && a.ClaimId != null).Select(a => a.Question.QuestionKey).ToListAsync());
        kept.Should().Contain("claim_credits").And.NotContain("claim_credits_where");
    }

    [Fact]
    public async Task A_required_question_the_college_added_must_be_answered_and_the_server_says_which()
    {
        await _host.SeedAsync();
        var maya = await MayaAsync();
        await PublishRequiredQuestionAsync();
        var claim = await StartSalemAsync(maya);

        var empty = await AsStudent(maya, (_, f) => f.SaveAsync(claim.ClaimNumber, Request(("claim_credits", false)), default));
        var evaluation = (await AsStudent(maya, (_, f) => f.EvaluateAsync(claim.ClaimNumber, Request(), default))).Data!;

        empty.Success.Should().BeFalse();
        empty.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        empty.Errors.Should().ContainKey(RequiredKey(evaluation));
        evaluation.RequiredQuestions.Should().Contain(RequiredKey(evaluation));
        (await _host.Query(db => db.ProfileAnswers.CountAsync(a => a.ClaimId != null))).Should().Be(0);
        (await AsStudent(maya, (c, _) => c.ReviewAsync(claim.ClaimNumber, default))).Data!.Steps.Single(s => s.Key == "college").Valid.Should().BeFalse();
    }

    [Fact]
    public async Task A_claim_keeps_the_form_it_started_with_when_the_college_publishes_a_new_one()
    {
        await _host.SeedAsync();
        var maya = await MayaAsync();
        var claim = await StartSalemAsync(maya);
        var before = (await AsStudent(maya, (_, f) => f.GetAsync(claim.ClaimNumber, null, default))).Data!;

        await PublishRequiredQuestionAsync();

        var after = (await AsStudent(maya, (_, f) => f.GetAsync(claim.ClaimNumber, null, default))).Data!;
        after.TemplateVersion.Should().Be(before.TemplateVersion);
        after.Sections.SelectMany(s => s.Questions).Count().Should().Be(before.Sections.SelectMany(s => s.Questions).Count());
    }

    [Fact]
    public async Task Another_students_claim_form_is_not_found_and_a_submitted_claim_cannot_be_saved()
    {
        await _host.SeedAsync();
        var maya = await MayaAsync();
        var other = await _host.Query(db => db.Students.Where(s => s.Id != maya).Select(s => s.Id).FirstAsync());
        var claim = await StartSalemAsync(maya);

        (await AsStudent(other, (_, f) => f.GetAsync(claim.ClaimNumber, null, default))).ErrorCode.Should().Be(ErrorCodes.NotFound);
        (await AsStudent(other, (_, f) => f.SaveAsync(claim.ClaimNumber, Request(("claim_credits", true)), default))).Success.Should().BeFalse();

        await _host.Query(async db => { (await db.Claims.SingleAsync(c => c.ClaimNumber == claim.ClaimNumber)).Status = ClaimStatus.Submitted; await db.SaveChangesAsync(); return 0; });
        (await AsStudent(maya, (_, f) => f.SaveAsync(claim.ClaimNumber, Request(("claim_credits", true)), default))).ErrorCode.Should().Be("CLAIM_NOT_DRAFT");
    }

    // ---------- helpers ----------

    private static string RequiredKey(ClaimFormEvaluationDto evaluation) =>
        evaluation.RequiredQuestions.Single(k => k.Contains("orientation", StringComparison.OrdinalIgnoreCase));

    /// <summary>Dana adds a required question to Salem State's form and publishes it.</summary>
    private async Task PublishRequiredQuestionAsync()
    {
        var dana = await _host.StaffAsync("dana", RoleConstants.InstitutionUser);
        dana.InstitutionId = await _host.Query(db => db.AppUsers.Where(u => u.Id == dana.UserId).Select(u => u.InstitutionId).SingleAsync());
        _host.Db.CurrentUser = dana;
        var salem = await SalemAsync();
        await using var context = _host.Db.NewContext();
        var service = new ClaimFormService(new ProfileRepository(context), new UnitOfWork(context), dana, _host.Db.AuditContext, _host.Db.Clock);
        var added = await service.AddQuestionAsync(salem, new SaveClaimQuestionRequest { Label = "Which orientation date works for you?", FieldType = ProfileFieldType.ShortText, IsRequired = true }, default);
        added.Success.Should().BeTrue(added.Message);
        var published = await service.PublishAsync(salem, new ReasonRequest("Adding the orientation question for this term."), added.Data!.Draft!.Version, default);
        published.Success.Should().BeTrue(published.Message);
    }
}
