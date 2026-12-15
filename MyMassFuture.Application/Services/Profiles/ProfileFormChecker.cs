using MyMassFuture.Shared.DTOs.Profiles;

namespace MyMassFuture.Application.Services.Profiles;

/// <summary>
/// Validates every shown question of a built form (profile-question-types.md section 7): hidden sections and questions
/// are skipped, required comes from the placement and its rules, a Reference is validated as its target under the
/// target's key, and questions in a repeatable entry use the entry's facts.
/// </summary>
internal static class ProfileFormChecker
{
    public static PreviewCheckDto Check(ProfileFormModel model, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(model);
        var errors = new List<PreviewCheckErrorDto>();
        var reported = new HashSet<(string, string?, string)>();

        void Validate(string sectionKey, string? entryId, ProfileFormQuestion question, object? value, IReadOnlyDictionary<string, object?> facts)
        {
            if (!ProfileRuleEvaluator.IsVisible(question.Rules, facts))
            {
                return;
            }

            var required = ProfileRuleEvaluator.IsRequired(question.Rules, question.Placement.IsRequired, facts);
            var codes = ProfileAnswerValidator.Validate(
                question.FieldType, question.Config, question.Choices?.Select(c => c.Code).ToList(), value, required, facts, today, model.DefaultSignatureFact);
            if (codes.Count > 0 && reported.Add((sectionKey, entryId, question.ValueKey)))
            {
                errors.Add(new PreviewCheckErrorDto(sectionKey, entryId, question.ValueKey, codes));
            }
        }

        void Visit(ProfileFormSection section)
        {
            if (!ProfileRuleEvaluator.IsVisible(section.Rules, model.Facts))
            {
                return;
            }

            var key = section.Section.SectionKey;
            if (section.Entries is { } entries)
            {
                foreach (var entry in entries)
                {
                    foreach (var question in section.Questions)
                    {
                        Validate(key, entry.Id, question, entry.Values.GetValueOrDefault(question.ValueKey), entry.Facts);
                    }
                }
            }
            else
            {
                foreach (var question in section.Questions)
                {
                    Validate(key, null, question, question.Value, model.Facts);
                }
            }

            foreach (var sub in section.SubSections)
            {
                Visit(sub);
            }
        }

        foreach (var section in model.Sections)
        {
            Visit(section);
        }

        return new PreviewCheckDto(errors, model.Calculated);
    }
}
