using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Profiles;

/// <summary>
/// The section library and question bank (03-business-rules.md section 2.1). Sections and questions are shared by every
/// template that places them, so each change carries a reason. There is no delete: set IsActive false.
/// </summary>
public sealed class ProfileLibraryService : IProfileLibraryService
{
    public const int KeyMaxLength = 60;
    public const int TitleMaxLength = 150;
    public const int LabelMaxLength = 200;
    public const int TextMaxLength = 500;
    public const int PlaceholderMaxLength = 100;
    public const int MaxEntriesLimit = 20;

    /// <summary>The languages besides English that wording can be translated into.</summary>
    public static readonly IReadOnlySet<string> TranslationLanguages = new HashSet<string>(StringComparer.Ordinal) { "es", "zh", "ar", "ru" };

    private readonly IProfileRepository _profiles;
    private readonly IReferenceRepository _reference;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IAuditContext _auditContext;

    public ProfileLibraryService(IProfileRepository profiles, IReferenceRepository reference, IUnitOfWork unitOfWork, IAuditContext auditContext)
    {
        _profiles = profiles;
        _reference = reference;
        _unitOfWork = unitOfWork;
        _auditContext = auditContext;
    }

    public async Task<ServiceResult<GridResult<ProfileSectionAdminDto>>> GetSectionsAsync(CancellationToken cancellationToken)
    {
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        var items = index.Catalog.Sections.OrderBy(s => s.Title, StringComparer.Ordinal).Select(index.ToSectionDto).ToList();
        return ServiceResult<GridResult<ProfileSectionAdminDto>>.Ok(Grid(items));
    }

    public async Task<ServiceResult<ProfileSectionAdminDto>> CreateSectionAsync(SaveProfileSectionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: true, cancellationToken));
        if (CheckSection(index, request, null) is { } failure)
        {
            return failure;
        }

        var item = request.Item;
        var section = new ProfileSection
        {
            Id = Guid.NewGuid(),
            SectionKey = item.SectionKey,
            ParentSectionId = item.ParentSectionId,
            SortOrder = index.Catalog.Sections.Count(s => s.ParentSectionId == item.ParentSectionId) + 1,
        };
        ApplySection(section, item);
        foreach (var (placement, i) in item.Questions.Select((p, i) => (p, i)))
        {
            section.Questions.Add(NewPlacement(placement, i));
        }

        _profiles.AddSection(section);
        _auditContext.Reason = request.Reason.Trim();
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await SectionAsync(section.Id, cancellationToken);
    }

    public async Task<ServiceResult<ProfileSectionAdminDto>> UpdateSectionAsync(Guid id, SaveProfileSectionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: true, cancellationToken));
        if (index.Section(id) is not { } section)
        {
            return ServiceResult<ProfileSectionAdminDto>.NotFound();
        }

        if (CheckSection(index, request, section) is { } failure)
        {
            return failure;
        }

        var item = request.Item;
        ApplySection(section, item);
        if (item.SortOrder > 0)
        {
            section.SortOrder = item.SortOrder;
        }

        var wanted = item.Questions.Select(p => p.QuestionId).ToHashSet();
        foreach (var dropped in section.Questions.Where(p => !wanted.Contains(p.QuestionId)).ToList())
        {
            section.Questions.Remove(dropped);
            _profiles.RemoveSectionPlacement(dropped);
        }

        foreach (var (placement, i) in item.Questions.Select((p, i) => (p, i)))
        {
            var existing = section.Questions.FirstOrDefault(p => p.QuestionId == placement.QuestionId);
            if (existing is null)
            {
                section.Questions.Add(NewPlacement(placement, i));
                continue;
            }

            existing.SortOrder = i + 1;
            existing.IsRequired = placement.IsRequired;
            existing.RulesJson = ProfileJson.WriteRules(placement.Rules);
            existing.IsActive = placement.IsActive;
        }

        _auditContext.Reason = request.Reason.Trim();
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await SectionAsync(section.Id, cancellationToken);
    }

    public async Task<ServiceResult<GridResult<ProfileQuestionAdminDto>>> GetQuestionsAsync(CancellationToken cancellationToken)
    {
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        var items = index.Catalog.Questions.OrderBy(q => q.QuestionKey, StringComparer.Ordinal).Select(index.ToQuestionDto).ToList();
        return ServiceResult<GridResult<ProfileQuestionAdminDto>>.Ok(Grid(items));
    }

    public async Task<ServiceResult<ProfileQuestionAdminDto>> GetQuestionAsync(Guid id, CancellationToken cancellationToken)
    {
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        return index.Question(id) is { } question
            ? ServiceResult<ProfileQuestionAdminDto>.Ok(index.ToQuestionDto(question))
            : ServiceResult<ProfileQuestionAdminDto>.NotFound();
    }

    public async Task<ServiceResult<ProfileQuestionAdminDto>> CreateQuestionAsync(SaveProfileQuestionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: true, cancellationToken));
        if (await CheckQuestionAsync(index, request, null, cancellationToken) is { } failure)
        {
            return failure;
        }

        var question = new ProfileQuestion { Id = Guid.NewGuid(), QuestionKey = request.Item.QuestionKey };
        ApplyQuestion(question, request.Item);
        _profiles.AddQuestion(question);
        _auditContext.Reason = request.Reason.Trim();
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await QuestionAsync(question.Id, cancellationToken);
    }

    public async Task<ServiceResult<ProfileQuestionAdminDto>> UpdateQuestionAsync(Guid id, SaveProfileQuestionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: true, cancellationToken));
        if (index.Question(id) is not { } question)
        {
            return ServiceResult<ProfileQuestionAdminDto>.NotFound();
        }

        if (await CheckQuestionAsync(index, request, question, cancellationToken) is { } failure)
        {
            return failure;
        }

        question.QuestionKey = request.Item.QuestionKey;
        ApplyQuestion(question, request.Item);
        _auditContext.Reason = request.Reason.Trim();
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await QuestionAsync(question.Id, cancellationToken);
    }

    private ServiceResult<ProfileSectionAdminDto>? CheckSection(ProfileCatalogIndex index, SaveProfileSectionRequest request, ProfileSection? editing)
    {
        static ServiceResult<ProfileSectionAdminDto> Invalid(string message) =>
            ServiceResult<ProfileSectionAdminDto>.Invalid(ErrorCodes.ValidationFailed, message);

        var item = request.Item;
        if (item is null)
        {
            return Invalid("Send the section.");
        }

        if (item.SectionKey is null || !ProfileTemplateService.KeyPattern().IsMatch(item.SectionKey) || item.SectionKey.Length > KeyMaxLength)
        {
            return Invalid("Use lowercase letters, numbers and underscores for the key.");
        }

        if (editing is not null && editing.SectionKey != item.SectionKey)
        {
            return Invalid("A section key cannot change.");
        }

        if (editing is null && index.Catalog.Sections.Any(s => s.SectionKey == item.SectionKey))
        {
            return ServiceResult<ProfileSectionAdminDto>.Conflict(ProfileErrorCodes.KeyTaken, "That key is already used.");
        }

        var title = item.Title?.Trim() ?? string.Empty;
        if (title.Length == 0 || title.Length > TitleMaxLength)
        {
            return Invalid($"Enter a title of {TitleMaxLength} characters or fewer.");
        }

        if ((item.Description?.Length ?? 0) > TextMaxLength)
        {
            return Invalid("The description is too long.");
        }

        if (item.ParentSectionId is { } parentId)
        {
            if (index.Section(parentId) is not { } parent)
            {
                return Invalid("Unknown parent section.");
            }

            if (parent.ParentSectionId is not null || (editing is not null && index.SubSectionsOf(editing.Id).Count > 0))
            {
                return ServiceResult<ProfileSectionAdminDto>.Invalid(ProfileErrorCodes.SectionTooDeep, "Sections nest one level only.");
            }
        }

        if (editing is not null && editing.ParentSectionId != item.ParentSectionId)
        {
            return Invalid("A section cannot move to another parent.");
        }

        if (item.IsRepeatable)
        {
            var min = item.MinEntries ?? 1;
            var max = item.MaxEntries ?? MaxEntriesLimit;
            if (min < 0 || max < 1 || max > MaxEntriesLimit || min > max)
            {
                return Invalid($"Entries must be between 0 and {MaxEntriesLimit}, minimum first.");
            }
        }

        var ids = item.Questions.Select(p => p.QuestionId).ToList();
        if (ids.Distinct().Count() != ids.Count || ids.Any(qid => index.Question(qid) is null))
        {
            return Invalid("Place each question once.");
        }

        if (item.IsRepeatable && ids.Select(index.Question).Any(q => q!.BoundFieldPolicyId is not null || q.FieldType == ProfileFieldType.File))
        {
            return Invalid("A repeating section cannot hold record fields or file uploads.");
        }

        if (!RulesAreValid(item.Rules) || item.Questions.Any(p => !RulesAreValid(p.Rules)))
        {
            return Invalid("Check the rules: each condition needs a fact and a known operator.");
        }

        if (!TranslationsAreValid(item.Translations, t => t.Title, TitleMaxLength, t => t.Description, TextMaxLength))
        {
            return Invalid("Translations need a title, within the same lengths, in Spanish, Chinese, Arabic or Russian.");
        }

        var inPublished = editing is not null && index.TemplatesUsing(editing).Any(t => t.Status == PublishStatus.Published);
        if (editing is { IsActive: true } && !item.IsActive && inPublished)
        {
            return ServiceResult<ProfileSectionAdminDto>.Conflict(
                ProfileErrorCodes.QuestionInUse, "This section is in a published template. Remove it in a new version first.");
        }

        return ReasonRules.IsValid(request.Reason) ? null : ServiceResult<ProfileSectionAdminDto>.Invalid(ErrorCodes.ReasonRequired, "Enter a reason.");
    }

    private async Task<ServiceResult<ProfileQuestionAdminDto>?> CheckQuestionAsync(
        ProfileCatalogIndex index, SaveProfileQuestionRequest request, ProfileQuestion? editing, CancellationToken cancellationToken)
    {
        static ServiceResult<ProfileQuestionAdminDto> Invalid(string message) =>
            ServiceResult<ProfileQuestionAdminDto>.Invalid(ErrorCodes.ValidationFailed, message);

        var item = request.Item;
        if (item is null)
        {
            return Invalid("Send the question.");
        }

        if (item.QuestionKey is null || !ProfileTemplateService.KeyPattern().IsMatch(item.QuestionKey) || item.QuestionKey.Length > KeyMaxLength)
        {
            return Invalid("Use lowercase letters, numbers and underscores for the key.");
        }

        if (index.Catalog.Questions.Any(q => q.QuestionKey == item.QuestionKey && q.Id != editing?.Id))
        {
            return ServiceResult<ProfileQuestionAdminDto>.Conflict(ProfileErrorCodes.KeyTaken, "That key is already used.");
        }

        if (!Enum.IsDefined(item.FieldType))
        {
            return Invalid("Choose the answer type.");
        }

        var label = item.Label?.Trim() ?? string.Empty;
        if (label.Length == 0 || label.Length > LabelMaxLength)
        {
            return Invalid($"Enter a question of {LabelMaxLength} characters or fewer.");
        }

        if ((item.HelpText?.Length ?? 0) > TextMaxLength || (item.Placeholder?.Length ?? 0) > PlaceholderMaxLength)
        {
            return Invalid("The help text or placeholder is too long.");
        }

        var needsChoices = ProfileTemplateProblems.IsChoice(item.FieldType);
        var category = string.IsNullOrWhiteSpace(item.ChoiceCategory) ? null : item.ChoiceCategory;
        if (needsChoices != (category is not null))
        {
            return Invalid(needsChoices ? "Choose the list of choices." : "Only choice questions have choices.");
        }

        IReadOnlyCollection<string> choiceCodes = [];
        if (category is not null)
        {
            // Only active Lookup Categories are listed, so an unknown or inactive list is refused.
            var categories = await _reference.GetChoiceCategoriesAsync(cancellationToken);
            if (categories.FirstOrDefault(c => c.Code == category) is not { } found)
            {
                return Invalid("Choose an active list of choices from Lookup Categories.");
            }

            choiceCodes = found.Choices.Select(c => c.Code).ToHashSet(StringComparer.Ordinal);
        }

        var config = ProfileQuestionConfigRules.Applicable(item.FieldType, item.Config);
        IReadOnlyCollection<string> uploadTypes = item.FieldType == ProfileFieldType.File && config.AcceptedFileTypes is not null
            ? await _reference.GetAllowedUploadTypesAsync(cancellationToken)
            : [];
        var configErrors = ProfileQuestionConfigRules.Check(
            item.FieldType, config, new ProfileConfigContext(item.QuestionKey, editing?.Id, choiceCodes, uploadTypes, index.Catalog.Questions));
        if (configErrors.Count > 0)
        {
            return ServiceResult<ProfileQuestionAdminDto>.ValidationFailed(configErrors);
        }

        if (!TranslationsAreValid(item.Translations, t => t.Label, LabelMaxLength, t => t.HelpText, TextMaxLength)
            || item.Translations.Values.Any(t => (t.Placeholder?.Length ?? 0) > PlaceholderMaxLength))
        {
            return Invalid("Translations need the question, within the same lengths, in Spanish, Chinese, Arabic or Russian.");
        }

        if (editing is not null)
        {
            var locked = editing.QuestionKey != item.QuestionKey || editing.FieldType != item.FieldType || editing.ChoiceCategory != category;
            if (locked && editing.BoundFieldPolicyId is not null)
            {
                return Invalid("A question that reads the student record keeps its key, answer type and choices.");
            }

            if (locked && index.AnswerCount(editing.Id) > 0)
            {
                return ServiceResult<ProfileQuestionAdminDto>.Conflict(ProfileErrorCodes.QuestionInUse,
                    "This question has answers, so its key, answer type and choices cannot change. Add a new question instead.");
            }

            var placedIn = index.Catalog.Sections.Where(s => s.Questions.Any(p => p.QuestionId == editing.Id)).ToList();
            if (item.FieldType == ProfileFieldType.File && placedIn.Any(s => s.IsRepeatable))
            {
                return Invalid("A repeating section cannot hold record fields or file uploads.");
            }

            var inPublished = placedIn
                .Where(s => s.Questions.Any(p => p.QuestionId == editing.Id && p.IsActive))
                .Any(s => index.TemplatesUsing(s).Any(t => t.Status == PublishStatus.Published));
            if (editing.IsActive && !item.IsActive && inPublished)
            {
                return ServiceResult<ProfileQuestionAdminDto>.Conflict(
                    ProfileErrorCodes.QuestionInUse, "This question is in a published template. Remove it in a new version first.");
            }
        }

        return ReasonRules.IsValid(request.Reason) ? null : ServiceResult<ProfileQuestionAdminDto>.Invalid(ErrorCodes.ReasonRequired, "Enter a reason.");
    }

    private static bool RulesAreValid(ProfileRuleSet? rules) =>
        new[] { rules?.ShowWhen, rules?.RequireWhen }.OfType<ProfileConditionGroup>().All(group =>
            (group.Match is null or "all" or "any")
            && group.Conditions.All(c => !string.IsNullOrWhiteSpace(c.Fact) && ProfileRuleOps.All.Contains(c.Op)));

    private static bool TranslationsAreValid<T>(
        IReadOnlyDictionary<string, T>? translations, Func<T, string?> main, int mainMax, Func<T, string?> text, int textMax) =>
        translations is null || translations.All(pair =>
            TranslationLanguages.Contains(pair.Key)
            && pair.Value is not null
            && !string.IsNullOrWhiteSpace(main(pair.Value))
            && main(pair.Value)!.Trim().Length <= mainMax
            && (text(pair.Value)?.Length ?? 0) <= textMax);

    private static void ApplySection(ProfileSection section, ProfileSectionItem item)
    {
        section.Title = item.Title.Trim();
        section.Description = Clean(item.Description);
        section.IsRepeatable = item.IsRepeatable;
        section.MinEntries = item.IsRepeatable ? item.MinEntries : null;
        section.MaxEntries = item.IsRepeatable ? item.MaxEntries : null;
        section.RulesJson = ProfileJson.WriteRules(item.Rules);
        section.IsActive = item.IsActive;
        section.TranslationsJson = ProfileJson.WriteTranslations(item.Translations?.ToDictionary(
            t => t.Key, t => new SectionTranslationDto(t.Value.Title.Trim(), Clean(t.Value.Description)), StringComparer.Ordinal));
    }

    private static void ApplyQuestion(ProfileQuestion question, ProfileQuestionItem item)
    {
        question.Label = item.Label.Trim();
        question.HelpText = Clean(item.HelpText);
        question.Placeholder = Clean(item.Placeholder);
        question.FieldType = item.FieldType;
        question.ChoiceCategory = ProfileTemplateProblems.IsChoice(item.FieldType) ? item.ChoiceCategory : null;
        var config = ProfileQuestionConfigRules.Applicable(item.FieldType, item.Config);
        question.ConfigJson = config == new ProfileQuestionConfig() ? null : ProfileJson.Write(config);
        question.IncludeInDelivery = item.IncludeInDelivery;
        question.IsActive = item.IsActive;
        question.TranslationsJson = ProfileJson.WriteTranslations(item.Translations?.ToDictionary(
            t => t.Key, t => new QuestionTranslationDto(t.Value.Label.Trim(), Clean(t.Value.HelpText), Clean(t.Value.Placeholder)), StringComparer.Ordinal));
    }

    private static ProfileSectionQuestion NewPlacement(ProfileSectionQuestionDto placement, int index) => new()
    {
        QuestionId = placement.QuestionId,
        SortOrder = index + 1,
        IsRequired = placement.IsRequired,
        RulesJson = ProfileJson.WriteRules(placement.Rules),
        IsActive = placement.IsActive,
    };

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static GridResult<T> Grid<T>(IReadOnlyList<T> items) => new() { Items = items, Page = 1, PageSize = items.Count, TotalCount = items.Count };

    private async Task<ServiceResult<ProfileSectionAdminDto>> SectionAsync(Guid id, CancellationToken cancellationToken)
    {
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        return ServiceResult<ProfileSectionAdminDto>.Ok(index.ToSectionDto(index.Section(id)!));
    }

    private async Task<ServiceResult<ProfileQuestionAdminDto>> QuestionAsync(Guid id, CancellationToken cancellationToken)
    {
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        return ServiceResult<ProfileQuestionAdminDto>.Ok(index.ToQuestionDto(index.Question(id)!));
    }
}
