using System.Linq.Expressions;
using System.Reflection;
using System.Text.RegularExpressions;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Reference;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Reference;

// The three Rules sets (DHE_CONSOLE_PLAN.md section 11, /rules/field-policies, /rules/identity-questions and
// /rules/task-templates): Program Administrators read and change them. There is no delete: questions and tasks are
// deactivated; field policies stay, one per field.

internal sealed class FieldPolicySet : ReferenceSet<FieldPolicy, FieldPolicyDto>
{
    /// <summary>
    /// System fields and fields kept for matching only (02-data-model.md section 2, Source "System", and MiddleSchoolName,
    /// which is never displayed): no policy shows them as profile fields.
    /// </summary>
    private static readonly HashSet<string> NeverShown = new(StringComparer.Ordinal)
    {
        nameof(Student.MiddleSchoolName), nameof(Student.HighSchoolId), nameof(Student.LinkStatus), nameof(Student.UserId),
        nameof(Student.User), nameof(Student.LinkedAt), nameof(Student.ProfileCompletenessPercent), nameof(Student.DeseRecordId),
        nameof(Student.LastDeseSyncAt), nameof(Student.IsActive), nameof(Student.Preference), nameof(StudentPreference.StudentId),
        nameof(StudentPreference.Student), nameof(StudentPreference.OnboardingStep), nameof(StudentPreference.OnboardingCompletedAt),
        nameof(StudentPreference.OnboardingSkippedAt),
    };

    /// <summary>The fields a policy can be added for, per record (the entity's own properties, not BaseEntity's).</summary>
    private static readonly IReadOnlyDictionary<string, HashSet<string>> Fields = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
    {
        [FieldPolicyValues.Student] = FieldsOf(typeof(Student)),
        [FieldPolicyValues.StudentPreference] = FieldsOf(typeof(StudentPreference)),
        [FieldPolicyValues.Guardian] = FieldsOf(typeof(Guardian)),
    };

    public override string Key => "field-policies";

    public override bool AdministratorsOnly => true;

    public override GridDefinition<FieldPolicyDto, FieldPolicyDto> Grid { get; } =
        new GridDefinition<FieldPolicyDto, FieldPolicyDto>("field-policies", p => p.Id, p => p)
            .Field("entityName", "Record", p => p.EntityName)
            .Field("fieldName", "Field", p => p.FieldName)
            .Field("section", "Section", p => p.Section)
            .Field("displayLabel", "Label", p => p.DisplayLabel)
            .Field("sourceLabel", "Source label", p => p.SourceLabel)
            .Field("studentEditable", "Student can edit", p => p.StudentEditable)
            .Field("requiresDheReview", "DHE review", p => p.RequiresDheReview)
            .Field("sortOrder", "Order", p => p.SortOrder)
            .Search(p => p.EntityName, p => p.FieldName, p => p.DisplayLabel, p => p.Section)
            .SortBy("entityName")
            .SortBy("sortOrder");

    protected override Expression<Func<FieldPolicy, FieldPolicyDto>> Projection(IReferenceDataRepository data) => p => new FieldPolicyDto
    {
        Id = p.Id,
        EntityName = p.EntityName,
        FieldName = p.FieldName,
        Section = p.Section,
        DisplayLabel = p.DisplayLabel,
        SourceLabel = p.SourceLabel,
        StudentEditable = p.StudentEditable,
        RequiresDheReview = p.RequiresDheReview,
        HelpText = p.HelpText,
        SortOrder = p.SortOrder,
    };

    protected override async Task<ServiceResult?> ApplyAsync(
        FieldPolicy entity, FieldPolicyDto item, bool isNew, ReferenceSaveContext context, CancellationToken cancellationToken)
    {
        var entityName = item.EntityName.Trim();
        var fieldName = item.FieldName.Trim();
        if (!isNew && (entityName != entity.EntityName || fieldName != entity.FieldName))
        {
            return Field("fieldName", "The record and field cannot change once the policy is created. Profile questions are bound to it.");
        }

        if (isNew)
        {
            if (!Fields.TryGetValue(entityName, out var known))
            {
                return Field("entityName", "Choose Student, StudentPreference or Guardian.");
            }

            if (!known.Contains(fieldName))
            {
                return Field("fieldName", $"{entityName} has no profile field with that name. New questions are added in the question bank, not as fields.");
            }

            if (await TakenAsync(context, entity.Id, p => p.EntityName == entityName && p.FieldName == fieldName, cancellationToken))
            {
                return Duplicate("This field already has a policy. Edit that one instead.");
            }
        }

        var section = item.Section.Trim();
        if (!FieldPolicyValues.Sections.Contains(section))
        {
            return Field("section", "Choose Identity, School, Contact or Preferences.");
        }

        if (item.RequiresDheReview && !item.StudentEditable)
        {
            return Field("requiresDheReview", "Only a field the student can edit can need DHE review.");
        }

        entity.EntityName = entityName;
        entity.FieldName = fieldName;
        entity.Section = section;
        entity.DisplayLabel = item.DisplayLabel.Trim();
        entity.SourceLabel = item.SourceLabel.Trim();
        entity.StudentEditable = item.StudentEditable;
        entity.RequiresDheReview = item.RequiresDheReview;
        entity.HelpText = Clean(item.HelpText);
        entity.SortOrder = item.SortOrder;
        return null;
    }

    private static HashSet<string> FieldsOf(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(p => p.Name)
            .Where(name => !NeverShown.Contains(name))
            .ToHashSet(StringComparer.Ordinal);
}

internal sealed class IdentityQuestionSet : ReferenceSet<IdentityQuestion, IdentityQuestionRuleDto>
{
    public override string Key => "identity-questions";

    public override bool AdministratorsOnly => true;

    public override GridDefinition<IdentityQuestionRuleDto, IdentityQuestionRuleDto> Grid { get; } =
        new GridDefinition<IdentityQuestionRuleDto, IdentityQuestionRuleDto>("identity-questions", q => q.Id, q => q)
            .Field("code", "Code", q => q.Code)
            .Field("prompt", "Question", q => q.Prompt)
            .Field("sourceField", "Answer from", q => q.SourceField)
            .Field("distractorRule", "Other choices from", q => q.DistractorRule)
            .Field("isSchoolHistory", "School history", q => q.IsSchoolHistory)
            .Field("choiceCount", "Choices", q => q.ChoiceCount)
            .Field("isActive", "Active", q => q.IsActive)
            .Search(q => q.Code, q => q.Prompt)
            .SortBy("code");

    protected override Expression<Func<IdentityQuestion, IdentityQuestionRuleDto>> Projection(IReferenceDataRepository data) => q => new IdentityQuestionRuleDto
    {
        Id = q.Id,
        Code = q.Code,
        Prompt = q.Prompt,
        SourceField = q.SourceField,
        IsSchoolHistory = q.IsSchoolHistory,
        DistractorRule = q.DistractorRule,
        ChoiceCount = q.ChoiceCount,
        IsActive = q.IsActive,
    };

    protected override async Task<ServiceResult?> ApplyAsync(
        IdentityQuestion entity, IdentityQuestionRuleDto item, bool isNew, ReferenceSaveContext context, CancellationToken cancellationToken)
    {
        var code = item.Code.Trim();
        if (!isNew && code != entity.Code)
        {
            return Field("code", "The code cannot change once it is created, because link attempts keep it. Add a new question instead.");
        }

        if (isNew && await TakenAsync(context, entity.Id, q => q.Code == code, cancellationToken))
        {
            return Duplicate("Another identity question already uses that code.");
        }

        var sourceField = item.SourceField.Trim();
        if (!IdentityQuestionSources.DistractorRuleBySource.TryGetValue(sourceField, out var distractorRule))
        {
            return Field("sourceField", "Choose a student field from the list.");
        }

        if (item.DistractorRule.Trim() != distractorRule)
        {
            return Field("distractorRule", $"Answers from {sourceField} take their other choices from {distractorRule}.");
        }

        // 03-business-rules.md section 1.3: a set has IdentityQuestionsPerSet questions with at least one school history
        // question. A change that takes a question out of the pool may not leave fewer than that.
        var leavesPool = !isNew && entity.IsActive && !item.IsActive;
        var leavesSchoolHistory = !isNew && entity.IsActive && entity.IsSchoolHistory && !(item.IsActive && item.IsSchoolHistory);
        if (leavesPool || leavesSchoolHistory)
        {
            var others = await context.Query.ToListAsync(
                context.Data.Query<IdentityQuestion>().Where(q => q.IsActive && q.Id != entity.Id).Select(q => q.IsSchoolHistory), cancellationToken);
            var perSet = await PerSetAsync(context, cancellationToken);
            if (leavesPool && others.Count < perSet)
            {
                return InUse($"Students answer {perSet} questions, so at least {perSet} must stay active. Add or turn on another question first.");
            }

            if (leavesSchoolHistory && !others.Contains(true))
            {
                return InUse("Every set needs a school history question, so at least one must stay active. Add or turn on another one first.");
            }
        }

        entity.Code = code;
        entity.Prompt = item.Prompt.Trim();
        entity.SourceField = sourceField;
        entity.IsSchoolHistory = item.IsSchoolHistory;
        entity.DistractorRule = distractorRule;
        entity.ChoiceCount = item.ChoiceCount;
        entity.IsActive = item.IsActive;
        return null;
    }

    /// <summary>The questions in a set, from Program Settings (the entity's default when there is no settings row yet).</summary>
    private static async Task<int> PerSetAsync(ReferenceSaveContext context, CancellationToken cancellationToken)
    {
        var values = await context.Query.ToListAsync(
            context.Data.Query<ProgramSetting>().Select(s => s.IdentityQuestionsPerSet).Take(1), cancellationToken);
        return values.Count > 0 ? values[0] : new ProgramSetting().IdentityQuestionsPerSet;
    }
}

internal sealed partial class TaskTemplateSet : ReferenceSet<TaskTemplate, TaskTemplateDto>
{
    public override string Key => "task-templates";

    public override bool AdministratorsOnly => true;

    public override GridDefinition<TaskTemplateDto, TaskTemplateDto> Grid { get; } =
        new GridDefinition<TaskTemplateDto, TaskTemplateDto>("task-templates", t => t.Id, t => t)
            .Field("code", "Code", t => t.Code)
            .Field("title", "Title", t => t.Title)
            .Field("stage", "Stage", t => t.Stage)
            .Field("appliesWhen", "Applies when", t => t.AppliesWhen)
            .Field("dueRule", "Due", t => t.DueRule)
            .Field("dueDays", "Days", t => t.DueDays)
            .Field("completionMode", "Completed by", t => t.CompletionMode)
            .Field("systemEventCode", "Completing event", t => t.SystemEventCode)
            .Field("sortOrder", "Order", t => t.SortOrder)
            .Field("isActive", "Active", t => t.IsActive)
            .Search(t => t.Code, t => t.Title)
            .SortBy("sortOrder")
            .SortBy("code");

    protected override Expression<Func<TaskTemplate, TaskTemplateDto>> Projection(IReferenceDataRepository data) => t => new TaskTemplateDto
    {
        Id = t.Id,
        Code = t.Code,
        Title = t.Title,
        Description = t.Description,
        Stage = t.Stage,
        AppliesWhen = t.AppliesWhen,
        DueRule = t.DueRule,
        DueDays = t.DueDays,
        CompletionMode = t.CompletionMode,
        SystemEventCode = t.SystemEventCode,
        SortOrder = t.SortOrder,
        IsActive = t.IsActive,
    };

    protected override async Task<ServiceResult?> ApplyAsync(
        TaskTemplate entity, TaskTemplateDto item, bool isNew, ReferenceSaveContext context, CancellationToken cancellationToken)
    {
        var code = item.Code.Trim();
        if (!isNew && code != entity.Code)
        {
            return Field("code", "The code cannot change once it is created, because student tasks keep it. Add a new task instead.");
        }

        if (isNew && await TakenAsync(context, entity.Id, t => t.Code == code, cancellationToken))
        {
            return Duplicate("Another task template already uses that code.");
        }

        if (!Enum.IsDefined(item.Stage))
        {
            return Field("stage", "Choose a stage from the list.");
        }

        if (!Enum.IsDefined(item.AppliesWhen))
        {
            return Field("appliesWhen", "Choose when the task applies from the list.");
        }

        if (!Enum.IsDefined(item.DueRule))
        {
            return Field("dueRule", "Choose a due rule from the list.");
        }

        if (!Enum.IsDefined(item.CompletionMode))
        {
            return Field("completionMode", "Choose who completes the task.");
        }

        var title = item.Title.Trim();
        var unknown = MergeField().Matches(title).Select(m => m.Value).FirstOrDefault(f => !TaskTemplateMergeFields.All.Contains(f));
        if (unknown is not null)
        {
            return Field("title", $"{unknown} is not a merge field. Use {string.Join(", ", TaskTemplateMergeFields.All)}.");
        }

        if (item.DueRule == DueRule.None && item.DueDays is not null)
        {
            return Field("dueDays", "Leave the days empty when the task has no due date.");
        }

        if (item.DueRule != DueRule.None && item.DueDays is null)
        {
            return Field("dueDays", "Enter the number of days for the due rule.");
        }

        var eventCode = Clean(item.SystemEventCode);
        string? systemEvent = null;
        if (item.CompletionMode == CompletionMode.System)
        {
            if (eventCode is null || eventCode.Any(char.IsAsciiDigit) ||
                !Enum.TryParse<ClaimEventType>(eventCode, ignoreCase: false, out var parsed) || !Enum.IsDefined(parsed))
            {
                return Field("systemEventCode", "Choose the event that completes the task.");
            }

            systemEvent = parsed.ToString();
        }
        else if (eventCode is not null)
        {
            return Field("systemEventCode", "Only a task the system completes has a completing event.");
        }

        entity.Code = code;
        entity.Title = title;
        entity.Description = Clean(item.Description);
        entity.Stage = item.Stage;
        entity.AppliesWhen = item.AppliesWhen;
        entity.DueRule = item.DueRule;
        entity.DueDays = item.DueDays;
        entity.CompletionMode = item.CompletionMode;
        entity.SystemEventCode = systemEvent;
        entity.SortOrder = item.SortOrder;
        entity.IsActive = item.IsActive;
        return null;
    }

    /// <summary>A <c>{{name}}</c> merge field in a title.</summary>
    [GeneratedRegex(@"\{\{[^{}]*\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex MergeField();
}
