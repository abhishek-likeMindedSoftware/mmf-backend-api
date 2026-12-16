using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Reference;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>
/// The Rules sets on the reference data engine (DHE_CONSOLE_PLAN.md section 11, /rules/*): field policies, identity questions
/// (03-business-rules.md section 1.3) and task templates. Program Administrators read and change them.
/// </summary>
public sealed class RuleSetServiceTests : IDisposable
{
    private const string Reason = "Updating the program rules for the new term.";

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Only_administrators_read_the_rules_sets()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();

        (await _host.Reference(erin, s => s.GetPageAsync<FieldPolicyDto>(new GridQuery(), default))).Data!.Items
            .Should().Contain(p => p.EntityName == FieldPolicyValues.Student && p.FieldName == "PreferredName");
        (await _host.Reference(erin, s => s.GetPageAsync<IdentityQuestionRuleDto>(new GridQuery(), default))).Data!.TotalCount.Should().Be(6);
        (await _host.Reference(erin, s => s.GetPageAsync<TaskTemplateDto>(new GridQuery(), default))).Data!.Items
            .Should().Contain(t => t.Code == "CLAIM_SPOT" && t.SystemEventCode == nameof(ClaimEventType.ClaimSubmitted));

        var luis = await _host.LuisAsync();
        var readOnly = await _host.ReadOnlyAsync();
        (await _host.Reference(luis, s => s.GetPageAsync<FieldPolicyDto>(new GridQuery(), default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.Reference(readOnly, s => s.GetPageAsync<IdentityQuestionRuleDto>(new GridQuery(), default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.Reference(readOnly, s => s.GetValuesAsync<TaskTemplateDto>(new GridValuesQuery { Field = "stage" }, default)))
            .Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.Reference(luis, s => s.GetAsync<TaskTemplateDto>(Guid.NewGuid(), default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.Reference(erin, s => s.GetAsync<TaskTemplateDto>(Guid.NewGuid(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
    }

    [Fact]
    public async Task A_field_policy_keeps_its_field_and_review_needs_an_editable_field()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var policy = await FieldPolicyAsync(erin, FieldPolicyValues.Student, "PreferredName");

        policy.DisplayLabel = "Name we greet you by";
        policy.HelpText = "  ";
        var saved = await _host.Reference(erin, s => s.UpdateAsync(policy.Id, Save(policy), default));
        saved.Success.Should().BeTrue(saved.Message);
        saved.Data!.DisplayLabel.Should().Be("Name we greet you by");
        saved.Data.HelpText.Should().BeNull();
        var audit = await _host.Query(db => db.AuditLogs.Where(a => a.EntityId == policy.Id).Select(a => a.Reason).ToListAsync());
        audit.Should().Contain(Reason);

        var moved = Copy(policy);
        moved.FieldName = "FirstName";
        (await _host.Reference(erin, s => s.UpdateAsync(policy.Id, Save(moved), default))).Errors.Should().ContainKey("fieldName");

        var review = Copy(policy);
        review.StudentEditable = false;
        review.RequiresDheReview = true;
        (await _host.Reference(erin, s => s.UpdateAsync(policy.Id, Save(review), default))).Errors.Should().ContainKey("requiresDheReview");

        var section = Copy(policy);
        section.Section = "Elsewhere";
        (await _host.Reference(erin, s => s.UpdateAsync(policy.Id, Save(section), default))).Errors.Should().ContainKey("section");

        (await _host.Reference(await _host.LuisAsync(), s => s.UpdateAsync(policy.Id, Save(policy), default))).Kind.Should().Be(ServiceResultKind.Forbidden);
    }

    [Fact]
    public async Task A_new_field_policy_is_for_a_real_profile_field_without_one()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var policy = new FieldPolicyDto
        {
            EntityName = FieldPolicyValues.Student, FieldName = "PreferredName", Section = FieldPolicyValues.IdentitySection,
            DisplayLabel = "Preferred name", SourceLabel = "You added this", StudentEditable = true,
        };

        (await _host.Reference(erin, s => s.CreateAsync(Save(policy), default))).ErrorCode.Should().Be(ReferenceErrorCodes.DuplicateCode);

        policy.FieldName = "FavoriteColor";
        (await _host.Reference(erin, s => s.CreateAsync(Save(policy), default))).Errors.Should().ContainKey("fieldName");

        policy.FieldName = "MiddleSchoolName";
        (await _host.Reference(erin, s => s.CreateAsync(Save(policy), default))).Errors.Should().ContainKey("fieldName");

        policy.EntityName = "Offer";
        (await _host.Reference(erin, s => s.CreateAsync(Save(policy), default))).Errors.Should().ContainKey("entityName");
    }

    [Fact]
    public async Task Identity_questions_keep_three_active_and_a_school_history_question()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var questions = (await _host.Reference(erin, s => s.GetPageAsync<IdentityQuestionRuleDto>(new GridQuery(), default))).Data!.Items;

        // Six active (three school history): three can go, the fourth may not.
        foreach (var code in new[] { IdentityQuestionCodes.Street, IdentityQuestionCodes.City, IdentityQuestionCodes.PhoneLast4 })
        {
            var off = Copy(questions.Single(q => q.Code == code));
            off.IsActive = false;
            var saved = await _host.Reference(erin, s => s.UpdateAsync(off.Id, Save(off), default));
            saved.Success.Should().BeTrue(saved.Message);
        }

        var fourth = Copy(questions.Single(q => q.Code == IdentityQuestionCodes.MiddleSchool));
        fourth.IsActive = false;
        (await _host.Reference(erin, s => s.UpdateAsync(fourth.Id, Save(fourth), default))).ErrorCode.Should().Be(ReferenceErrorCodes.InUse);

        // Two of the three school history questions can stop being school history; the last one cannot.
        foreach (var code in new[] { IdentityQuestionCodes.MiddleSchool, IdentityQuestionCodes.GraduationYear })
        {
            var notSchool = Copy(questions.Single(q => q.Code == code));
            notSchool.IsSchoolHistory = false;
            (await _host.Reference(erin, s => s.UpdateAsync(notSchool.Id, Save(notSchool), default))).Success.Should().BeTrue();
        }

        var last = Copy(questions.Single(q => q.Code == IdentityQuestionCodes.HighSchool));
        last.IsSchoolHistory = false;
        var refused = await _host.Reference(erin, s => s.UpdateAsync(last.Id, Save(last), default));
        refused.ErrorCode.Should().Be(ReferenceErrorCodes.InUse);
        (await _host.Query(db => db.IdentityQuestions.CountAsync(q => q.IsActive && q.IsSchoolHistory))).Should().Be(1);
    }

    [Fact]
    public async Task An_identity_question_takes_a_known_field_with_its_distractor_rule_and_keeps_its_code()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var question = new IdentityQuestionRuleDto
        {
            Code = "HIGH_SCHOOL_2", Prompt = "Which high school are you finishing at?", SourceField = IdentityQuestionSources.HighSchool,
            DistractorRule = IdentityQuestionSources.SameDistrictHighSchools, IsSchoolHistory = true,
        };

        var created = await _host.Reference(erin, s => s.CreateAsync(Save(question), default));
        created.Success.Should().BeTrue(created.Message);
        created.Data!.ChoiceCount.Should().Be(4);
        (await _host.Reference(erin, s => s.CreateAsync(Save(question), default))).ErrorCode.Should().Be(ReferenceErrorCodes.DuplicateCode);

        var recoded = Copy(created.Data);
        recoded.Code = "HIGH_SCHOOL_3";
        (await _host.Reference(erin, s => s.UpdateAsync(recoded.Id, Save(recoded), default))).Errors.Should().ContainKey("code");

        question.Code = "SHOE_SIZE";
        question.SourceField = "ShoeSize";
        (await _host.Reference(erin, s => s.CreateAsync(Save(question), default))).Errors.Should().ContainKey("sourceField");

        question.SourceField = IdentityQuestionSources.City;
        (await _host.Reference(erin, s => s.CreateAsync(Save(question), default))).Errors.Should().ContainKey("distractorRule");
    }

    [Fact]
    public async Task A_task_template_due_rule_and_completing_event_must_agree()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var task = new TaskTemplateDto
        {
            Code = "VISIT_CAMPUS", Title = "Visit {{institution}}", Stage = TaskStage.GetReady, AppliesWhen = TaskCondition.ClaimSubmitted,
            DueRule = DueRule.DaysBeforeTermStart, DueDays = 21, CompletionMode = CompletionMode.Student, SortOrder = 20,
        };

        var created = await _host.Reference(erin, s => s.CreateAsync(Save(task), default));
        created.Success.Should().BeTrue(created.Message);
        (await _host.Reference(erin, s => s.CreateAsync(Save(task), default))).ErrorCode.Should().Be(ReferenceErrorCodes.DuplicateCode);

        var edit = created.Data!;
        await Refused(erin, edit, t => t.DueDays = null, "dueDays");
        await Refused(erin, edit, t => t.DueRule = DueRule.None, "dueDays");
        await Refused(erin, edit, t => t.CompletionMode = CompletionMode.System, "systemEventCode");
        await Refused(erin, edit, t => t.SystemEventCode = nameof(ClaimEventType.Delivered), "systemEventCode");
        await Refused(erin, edit, t => (t.CompletionMode, t.SystemEventCode) = (CompletionMode.System, "NotAnEvent"), "systemEventCode");
        await Refused(erin, edit, t => t.Title = "Visit {{college}}", "title");
        await Refused(erin, edit, t => t.Stage = (TaskStage)99, "stage");
        await Refused(erin, edit, t => t.Code = "VISIT_CAMPUS_2", "code");

        var system = Copy(edit);
        (system.DueRule, system.DueDays, system.CompletionMode, system.SystemEventCode, system.IsActive) =
            (DueRule.None, null, CompletionMode.System, nameof(ClaimEventType.Delivered), false);
        var saved = await _host.Reference(erin, s => s.UpdateAsync(system.Id, Save(system), default));
        saved.Success.Should().BeTrue(saved.Message);
        saved.Data!.SystemEventCode.Should().Be(nameof(ClaimEventType.Delivered));
        saved.Data.IsActive.Should().BeFalse();
    }

    private async Task Refused(FakeCurrentUser user, TaskTemplateDto task, Action<TaskTemplateDto> change, string field)
    {
        var copy = Copy(task);
        change(copy);
        var result = await _host.Reference(user, s => s.UpdateAsync(copy.Id, Save(copy), default));
        result.ErrorCode.Should().Be(ErrorCodes.ValidationFailed, field);
        result.Errors.Should().ContainKey(field);
    }

    private async Task<FieldPolicyDto> FieldPolicyAsync(FakeCurrentUser user, string entityName, string fieldName)
    {
        var page = await _host.Reference(user, s => s.GetPageAsync<FieldPolicyDto>(
            new GridQuery { Filter = [$"entityName:eq:{entityName}", $"fieldName:eq:{fieldName}"] }, default));
        return page.Data!.Items.Single();
    }

    private static SaveReferenceRequest<T> Save<T>(T item)
        where T : class =>
        new() { Item = item, Reason = Reason };

    private static FieldPolicyDto Copy(FieldPolicyDto p) => new()
    {
        Id = p.Id, EntityName = p.EntityName, FieldName = p.FieldName, Section = p.Section, DisplayLabel = p.DisplayLabel,
        SourceLabel = p.SourceLabel, StudentEditable = p.StudentEditable, RequiresDheReview = p.RequiresDheReview, HelpText = p.HelpText,
        SortOrder = p.SortOrder,
    };

    private static IdentityQuestionRuleDto Copy(IdentityQuestionRuleDto q) => new()
    {
        Id = q.Id, Code = q.Code, Prompt = q.Prompt, SourceField = q.SourceField, IsSchoolHistory = q.IsSchoolHistory,
        DistractorRule = q.DistractorRule, ChoiceCount = q.ChoiceCount, IsActive = q.IsActive,
    };

    private static TaskTemplateDto Copy(TaskTemplateDto t) => new()
    {
        Id = t.Id, Code = t.Code, Title = t.Title, Description = t.Description, Stage = t.Stage, AppliesWhen = t.AppliesWhen,
        DueRule = t.DueRule, DueDays = t.DueDays, CompletionMode = t.CompletionMode, SystemEventCode = t.SystemEventCode,
        SortOrder = t.SortOrder, IsActive = t.IsActive,
    };
}
