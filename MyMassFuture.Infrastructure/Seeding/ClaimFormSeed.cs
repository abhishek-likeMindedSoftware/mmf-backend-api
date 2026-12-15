using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Common;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>
/// The DHE standard claim questions (decision D-07): one global form, published, that every college uses until it changes something.
/// It is complete from the start (no empty form). Also marks the UMass Lowell questions as that college's own, so a college copy never touches a global question.
/// </summary>
internal static class ClaimFormSeed
{
    public const string GlobalCode = "claim_questions";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<bool> IsNeededAsync(MyMassFutureDbContext db, CancellationToken cancellationToken) =>
        !await db.ProfileTemplates.IgnoreQueryFilters().AnyAsync(t => t.Code == GlobalCode, cancellationToken)
        || await db.ProfileSections.IgnoreQueryFilters().AnyAsync(s => s.SectionKey == "uml_questions" && s.OwnerInstitutionId == null, cancellationToken);

    public static async Task AddAsync(MyMassFutureDbContext db, DateTime now, CancellationToken cancellationToken)
    {
        if (!await db.ProfileTemplates.IgnoreQueryFilters().AnyAsync(t => t.Code == GlobalCode, cancellationToken))
        {
            AddGlobalForm(db, now);
        }

        var lowell = await db.Institutions.IgnoreQueryFilters().FirstOrDefaultAsync(i => i.Code == "UML", cancellationToken);
        if (lowell is null) return;
        var section = await db.ProfileSections.IgnoreQueryFilters().Include(s => s.Questions).FirstOrDefaultAsync(s => s.SectionKey == "uml_questions", cancellationToken);
        if (section is null) return;
        section.OwnerInstitutionId ??= lowell.Id;
        var questionIds = section.Questions.Select(p => p.QuestionId).ToList();
        foreach (var question in await db.ProfileQuestions.IgnoreQueryFilters().Where(q => questionIds.Contains(q.Id)).ToListAsync(cancellationToken))
        {
            question.OwnerInstitutionId ??= lowell.Id;
        }
    }

    private static void AddGlobalForm(MyMassFutureDbContext db, DateTime now)
    {
        ProfileQuestion Question(string key, string label, ProfileFieldType type, string? category = null, string? help = null, ProfileQuestionConfig? config = null) => new()
        {
            Id = Guid.NewGuid(),
            QuestionKey = key,
            Label = label,
            FieldType = type,
            ChoiceCategory = category,
            HelpText = help,
            IncludeInDelivery = true,
            ConfigJson = config is null ? null : JsonSerializer.Serialize(config, Json),
        };

        var credits = Question("claim_credits", "Do you already have college credits (for example from AP or dual enrollment)?", ProfileFieldType.YesNo);
        var creditsWhere = Question("claim_credits_where", "Where did you earn them?", ProfileFieldType.ShortText, config: new ProfileQuestionConfig { MaxLength = 150 });
        var support = Question("claim_support", "Which support would you like to hear about first?", ProfileFieldType.MultiChoice, LookupCategories.SupportNeeds,
            "Optional. Choose any that apply.");
        var note = Question("claim_note", "Is there anything else you want your college to know?", ProfileFieldType.LongText,
            help: "Optional. Please do not include health or financial details.", config: new ProfileQuestionConfig { MaxLength = 500 });
        db.ProfileQuestions.AddRange(credits, creditsWhere, support, note);

        var showWhenCredits = JsonSerializer.Serialize(
            new ProfileRuleSet(new ProfileConditionGroup("all", [new ProfileCondition("answer:" + credits.QuestionKey, "isTrue")]), null), Json);
        var section = new ProfileSection { Id = Guid.NewGuid(), SectionKey = "claim_standard", Title = "A few more questions", SortOrder = 1 };
        section.Questions.Add(new ProfileSectionQuestion { Question = credits, IsRequired = true, SortOrder = 1 });
        section.Questions.Add(new ProfileSectionQuestion { Question = creditsWhere, IsRequired = true, SortOrder = 2, RulesJson = showWhenCredits });
        section.Questions.Add(new ProfileSectionQuestion { Question = support, IsRequired = false, SortOrder = 3 });
        section.Questions.Add(new ProfileSectionQuestion { Question = note, IsRequired = false, SortOrder = 4 });
        db.ProfileSections.Add(section);

        var template = new ProfileTemplate
        {
            Id = Guid.NewGuid(),
            Code = GlobalCode,
            Name = "DHE standard claim questions",
            Description = "Asked when a student claims a spot. Every college uses this form until it changes something.",
            Purpose = ProfileTemplatePurpose.ClaimQuestions,
            Audience = ProfileAudience.Student,
            Version = 1,
            Status = PublishStatus.Published,
            PublishedAt = now,
            PublishedByUserName = ProfileTemplateSeed.PublishedBy,
        };
        template.Sections.Add(new ProfileTemplateSection { Section = section, SortOrder = 1 });
        db.ProfileTemplates.Add(template);
    }
}
