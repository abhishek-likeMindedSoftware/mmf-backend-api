using MyMassFuture.Application.Models.Profiles;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Profiles;

/// <summary>Lookups over a loaded <see cref="ProfileCatalog"/> and its mapping to the console DTOs.</summary>
internal sealed class ProfileCatalogIndex
{
    private readonly Dictionary<Guid, ProfileSection> _sections;
    private readonly Dictionary<Guid, ProfileQuestion> _questions;

    public ProfileCatalogIndex(ProfileCatalog catalog)
    {
        Catalog = catalog;
        _sections = catalog.Sections.ToDictionary(s => s.Id);
        _questions = catalog.Questions.ToDictionary(q => q.Id);
    }

    public ProfileCatalog Catalog { get; }

    public ProfileSection? Section(Guid id) => _sections.GetValueOrDefault(id);

    public ProfileQuestion? Question(Guid id) => _questions.GetValueOrDefault(id);

    public ProfileTemplate? Template(Guid id) => Catalog.Templates.FirstOrDefault(t => t.Id == id);

    /// <summary>
    /// The profile template that applies (03-business-rules.md section 2.1): the Published Profile template of the audience for
    /// the term, otherwise the Published one with no term; null when neither exists.
    /// </summary>
    public ProfileTemplate? ResolveProfile(ProfileAudience audience, Guid? termId) =>
        Catalog.Templates
            .Where(t => t is { Purpose: ProfileTemplatePurpose.Profile, Status: PublishStatus.Published } && t.Audience == audience
                && (t.TermId == null || t.TermId == termId))
            .OrderBy(t => t.TermId == null ? 1 : 0)
            .FirstOrDefault();

    public int AnswerCount(Guid questionId) => Catalog.AnswerCounts.GetValueOrDefault(questionId);

    public IReadOnlyList<ProfileSection> SubSectionsOf(Guid sectionId) =>
        Catalog.Sections.Where(s => s.ParentSectionId == sectionId).OrderBy(s => s.SortOrder).ThenBy(s => s.Title, StringComparer.Ordinal).ToList();

    public static IReadOnlyList<Guid> TopSectionIds(ProfileTemplate template) =>
        template.Sections.OrderBy(p => p.SortOrder).Select(p => p.SectionId).ToList();

    /// <summary>The template's sections in form order: each top-level section followed by its sub-sections.</summary>
    public IReadOnlyList<ProfileSection> SectionsInOrder(ProfileTemplate template) =>
        TopSectionIds(template)
            .Select(Section)
            .OfType<ProfileSection>()
            .SelectMany(top => new[] { top }.Concat(SubSectionsOf(top.Id)))
            .ToList();

    public static IEnumerable<ProfileSectionQuestion> ActivePlacements(ProfileSection section) =>
        section.Questions.Where(p => p.IsActive).OrderBy(p => p.SortOrder);

    public IReadOnlyList<ProfileQuestion> ActiveQuestionsOf(ProfileSection section) =>
        ActivePlacements(section).Select(p => Question(p.QuestionId)).OfType<ProfileQuestion>().Where(q => q.IsActive).ToList();

    public IEnumerable<ProfileTemplate> TemplatesUsing(ProfileSection section) =>
        Catalog.Templates.Where(t => t.Sections.Any(p => p.SectionId == (section.ParentSectionId ?? section.Id)));

    public ProfileTemplate? DraftOf(string code) =>
        Catalog.Templates.FirstOrDefault(t => t.Code == code && t.Status == PublishStatus.Draft);

    public ProfileTemplateRowDto ToRow(ProfileTemplate template)
    {
        var sections = SectionsInOrder(template);
        return new ProfileTemplateRowDto
        {
            Id = template.Id,
            Code = template.Code,
            Name = template.Name,
            Purpose = template.Purpose,
            Audience = template.Audience,
            TermCode = template.Term?.Code,
            InstitutionCode = template.Institution?.Code,
            Version = template.Version,
            Status = template.Status,
            SectionCount = sections.Count,
            QuestionCount = sections.Sum(s => ActiveQuestionsOf(s).Count),
            SubmissionCount = Catalog.SubmissionCounts.GetValueOrDefault(template.Id),
            PublishedAt = template.PublishedAt,
            PublishedBy = template.PublishedByUserName,
        };
    }

    public ProfileTemplateDetailDto ToDetail(
        ProfileTemplate template, IReadOnlyList<ActionStateDto> actions, Func<ProfileTemplate, bool> visible, bool hideDheOnly)
    {
        var row = ToRow(template);
        var sections = SectionsInOrder(template);
        var questionIds = sections.SelectMany(s => s.Questions.Select(p => p.QuestionId)).ToHashSet();
        return new ProfileTemplateDetailDto
        {
            Id = row.Id,
            Code = row.Code,
            Name = row.Name,
            Purpose = row.Purpose,
            Audience = row.Audience,
            TermCode = row.TermCode,
            InstitutionCode = row.InstitutionCode,
            Version = row.Version,
            Status = row.Status,
            SectionCount = row.SectionCount,
            QuestionCount = row.QuestionCount,
            SubmissionCount = row.SubmissionCount,
            PublishedAt = row.PublishedAt,
            PublishedBy = row.PublishedBy,
            Description = template.Description,
            Sections = template.Sections.OrderBy(p => p.SortOrder).Select((p, i) => new ProfileTemplatePlacementDto(p.SectionId, i + 1)).ToList(),
            Library = new ProfileLibraryDto(
                sections.Select(s => ToSectionDto(s, visible, hideDheOnly)).ToList(),
                Catalog.Questions.Where(q => questionIds.Contains(q.Id) && (!hideDheOnly || q.IncludeInDelivery)).Select(ToQuestionDto).ToList()),
            OtherVersions = Catalog.Templates
                .Where(t => t.Code == template.Code && t.Id != template.Id && visible(t))
                .OrderByDescending(t => t.Version)
                .Select(t => new ProfileTemplateVersionDto(t.Id, t.Version, t.Status))
                .ToList(),
            Actions = actions,
        };
    }

    public ProfileSectionAdminDto ToSectionDto(ProfileSection section) => ToSectionDto(section, _ => true, hideDheOnly: false);

    private ProfileSectionAdminDto ToSectionDto(ProfileSection section, Func<ProfileTemplate, bool> visible, bool hideDheOnly) => new()
    {
        Id = section.Id,
        SectionKey = section.SectionKey,
        Title = section.Title,
        Description = section.Description,
        ParentSectionId = section.ParentSectionId,
        IsRepeatable = section.IsRepeatable,
        MinEntries = section.MinEntries,
        MaxEntries = section.MaxEntries,
        Rules = ProfileJson.Rules(section.RulesJson),
        SortOrder = section.SortOrder,
        IsActive = section.IsActive,
        Translations = ProfileJson.Translations<SectionTranslationDto>(section.TranslationsJson),
        Questions = section.Questions
            .Where(p => !hideDheOnly || Question(p.QuestionId)?.IncludeInDelivery != false)
            .OrderBy(p => p.SortOrder)
            .Select(p => new ProfileSectionQuestionDto(p.QuestionId, p.SortOrder, p.IsRequired, ProfileJson.Rules(p.RulesJson), p.IsActive))
            .ToList(),
        SubSectionIds = SubSectionsOf(section.Id).Select(s => s.Id).ToList(),
        UsedInTemplates = TemplatesUsing(section)
            .Where(visible)
            .OrderBy(t => t.Code, StringComparer.Ordinal).ThenBy(t => t.Version)
            .Select(t => new ProfileTemplateUseDto(t.Id, t.Code, t.Version, t.Status))
            .ToList(),
    };

    public ProfileQuestionAdminDto ToQuestionDto(ProfileQuestion question) => new()
    {
        Id = question.Id,
        QuestionKey = question.QuestionKey,
        Label = question.Label,
        HelpText = question.HelpText,
        Placeholder = question.Placeholder,
        FieldType = question.FieldType,
        ChoiceCategory = question.ChoiceCategory,
        Config = ProfileJson.Config(question.ConfigJson),
        BoundField = BoundField(question),
        IncludeInDelivery = question.IncludeInDelivery,
        IsActive = question.IsActive,
        AnswerCount = AnswerCount(question.Id),
        Translations = ProfileJson.Translations<QuestionTranslationDto>(question.TranslationsJson),
        UsedInSections = Catalog.Sections
            .Where(s => s.Questions.Any(p => p.QuestionId == question.Id))
            .OrderBy(s => s.SectionKey, StringComparer.Ordinal)
            .Select(s => new ProfileSectionUseDto(s.Id, s.SectionKey))
            .ToList(),
    };

    public static string? BoundField(ProfileQuestion question) =>
        question.BoundFieldPolicy is { } policy ? $"{policy.EntityName}.{policy.FieldName}" : null;
}
