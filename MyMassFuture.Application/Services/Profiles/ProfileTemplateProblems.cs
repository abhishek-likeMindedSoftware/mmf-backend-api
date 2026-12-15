using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Profiles;

/// <summary>
/// Everything that stops a template publishing (03-business-rules.md section 2.1, "Publish validates the whole template").
/// The console mock (<c>problemsOf</c>) returns the same messages.
/// </summary>
internal static class ProfileTemplateProblems
{
    /// <param name="categoriesWithChoices">LookupValue categories that hold at least one active value.</param>
    public static IReadOnlyList<ProfileTemplateProblemDto> Find(
        ProfileCatalogIndex index, ProfileTemplate template, IReadOnlySet<string> categoriesWithChoices)
    {
        var problems = new List<ProfileTemplateProblemDto>();
        void Add(string message, string? sectionKey = null, string? questionKey = null) =>
            problems.Add(new ProfileTemplateProblemDto(sectionKey, questionKey, message));

        var sections = index.SectionsInOrder(template);
        if (sections.Count == 0)
        {
            Add("Add at least one section.");
        }

        var keysSoFar = new HashSet<string>(StringComparer.Ordinal);
        void CheckRules(string? rulesJson, string where, string sectionKey, string? questionKey)
        {
            var rules = ProfileJson.Rules(rulesJson);
            foreach (var group in new[] { rules?.ShowWhen, rules?.RequireWhen })
            {
                foreach (var condition in group?.Conditions ?? [])
                {
                    if (!condition.Fact.StartsWith(ProfileValues.AnswerFactPrefix, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var key = condition.Fact[ProfileValues.AnswerFactPrefix.Length..];
                    if (!keysSoFar.Contains(key))
                    {
                        Add($"{where} has a rule on \"{key}\", which is not a question placed earlier.", sectionKey, questionKey);
                    }
                }
            }
        }

        var visibleQuestions = 0;
        var activeKeys = index.Catalog.Questions.Where(q => q.IsActive).Select(q => q.QuestionKey).ToHashSet(StringComparer.Ordinal);
        foreach (var section in sections)
        {
            if (!section.IsActive)
            {
                Add($"Section \"{section.Title}\" is turned off. Remove it or turn it back on.", section.SectionKey);
            }

            CheckRules(section.RulesJson, $"Section \"{section.Title}\"", section.SectionKey, null);
            foreach (var placement in ProfileCatalogIndex.ActivePlacements(section))
            {
                if (index.Question(placement.QuestionId) is not { } question)
                {
                    continue;
                }

                var where = $"\"{question.Label}\" in {section.Title}";
                if (!question.IsActive)
                {
                    Add($"{where} is turned off.", section.SectionKey, question.QuestionKey);
                }

                if (IsAnswerable(question.FieldType))
                {
                    visibleQuestions++;
                }

                foreach (var key in QuestionsReadBy(question).Where(key => !activeKeys.Contains(key)))
                {
                    Add($"{where} refers to \"{key}\", which is missing or turned off.", section.SectionKey, question.QuestionKey);
                }

                if (IsChoice(question.FieldType) && (question.ChoiceCategory is null || !categoriesWithChoices.Contains(question.ChoiceCategory)))
                {
                    Add($"{where} has no choices to pick from.", section.SectionKey, question.QuestionKey);
                }

                if (question.BoundFieldPolicyId is not null && template.Purpose == ProfileTemplatePurpose.ClaimQuestions)
                {
                    Add($"{where} reads the student record, which claim questions cannot do.", section.SectionKey, question.QuestionKey);
                }

                if (question.BoundFieldPolicyId is not null && section.IsRepeatable)
                {
                    Add($"{where} reads the student record, which a repeating section cannot do.", section.SectionKey, question.QuestionKey);
                }

                if (question.FieldType == ProfileFieldType.File && (template.Audience == ProfileAudience.Guardian || section.IsRepeatable))
                {
                    Add($"{where} is a file upload, which guardian templates and repeating sections cannot have.", section.SectionKey, question.QuestionKey);
                }

                CheckRules(placement.RulesJson, where, section.SectionKey, question.QuestionKey);
                keysSoFar.Add(question.QuestionKey);
            }
        }

        if (sections.Count > 0 && visibleQuestions == 0)
        {
            Add("Add at least one question.");
        }

        return problems;
    }

    /// <summary>The types whose choices come from a LookupValue category (<c>ChoiceCategory</c>).</summary>
    public static bool IsChoice(ProfileFieldType type) =>
        type is ProfileFieldType.SingleChoice or ProfileFieldType.MultiChoice or ProfileFieldType.Ranking;

    /// <summary>Questions a person answers: they count for progress, missing answers and "at least one question".</summary>
    public static bool IsAnswerable(ProfileFieldType type) =>
        type is not (ProfileFieldType.Content or ProfileFieldType.Display or ProfileFieldType.Calculation or ProfileFieldType.Hidden);

    /// <summary>The question keys a Reference (its target), a Display (an <c>answer:</c> source) or a Calculation reads.</summary>
    public static IEnumerable<string> QuestionsReadBy(ProfileQuestion question)
    {
        var config = ProfileJson.Config(question.ConfigJson);
        return question.FieldType switch
        {
            ProfileFieldType.Reference when config.ReferenceKey is { } target => [target],
            ProfileFieldType.Display when config.Source is { } source && source.StartsWith(ProfileValues.AnswerFactPrefix, StringComparison.Ordinal) =>
                [source[ProfileValues.AnswerFactPrefix.Length..]],
            ProfileFieldType.Calculation when ProfileCalculator.Parse(config.Expression).Node is { } node =>
                ProfileCalculator.References(node).Where(name => !name.Contains('.', StringComparison.Ordinal)),
            _ => [],
        };
    }
}
