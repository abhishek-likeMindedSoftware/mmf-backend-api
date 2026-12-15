using System.Text.RegularExpressions;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Profiles;

/// <summary>
/// Profile templates in the console (03-business-rules.md section 2.1 "Authoring"): list, detail, draft edits, new
/// version, validate, publish, retire, history and preview. Institution users see only the Published claim questions
/// for their own college; anything else is 404.
/// </summary>
public sealed partial class ProfileTemplateService : IProfileTemplateService
{
    public const int CodeMaxLength = 40;
    public const int NameMaxLength = 150;
    public const int HistoryMax = 200;

    private const string NoEditor = "Only a Program Administrator can change templates.";

    private readonly IProfileRepository _profiles;
    private readonly IReferenceRepository _reference;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly IClock _clock;
    private readonly IGridService _grid;

    public ProfileTemplateService(
        IProfileRepository profiles,
        IReferenceRepository reference,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IAuditContext auditContext,
        IClock clock,
        IGridService grid)
    {
        _profiles = profiles;
        _reference = reference;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _clock = clock;
        _grid = grid;
    }

    /// <summary>
    /// The rows the caller may see, built in memory: section and question counts walk the nested sections, and the
    /// catalog is small (tens of versions). The grid engine then runs over this list.
    /// </summary>
    private async Task<IQueryable<ProfileTemplateRowDto>> VisibleRowsAsync(CancellationToken cancellationToken)
    {
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        var visible = VisibleToCaller();
        return index.Catalog.Templates.Where(visible).Select(index.ToRow).ToList().AsQueryable();
    }

    public async Task<ServiceResult<GridResult<ProfileTemplateRowDto>>> GetTemplatesAsync(GridQuery query, CancellationToken cancellationToken) =>
        await _grid.PageAsync(ProfileTemplateGrid.Grid, await VisibleRowsAsync(cancellationToken), query, cancellationToken);

    public async Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetTemplateValuesAsync(GridValuesQuery query, CancellationToken cancellationToken) =>
        await _grid.ValuesAsync(ProfileTemplateGrid.Grid, await VisibleRowsAsync(cancellationToken), query, cancellationToken);

    public async Task<ServiceResult<GridFile>> ExportTemplatesAsync(GridExportQuery query, CancellationToken cancellationToken) =>
        await _grid.ExportAsync(ProfileTemplateGrid.Grid, await VisibleRowsAsync(cancellationToken), query, cancellationToken);

    public async Task<ServiceResult<ProfileTemplateDetailDto>> GetTemplateAsync(Guid id, CancellationToken cancellationToken)
    {
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        var template = index.Template(id);
        return template is null || !VisibleToCaller()(template)
            ? ServiceResult<ProfileTemplateDetailDto>.NotFound()
            : ServiceResult<ProfileTemplateDetailDto>.Ok(Detail(index, template));
    }

    public async Task<ServiceResult<ProfileTemplateDetailDto>> CreateAsync(SaveProfileTemplateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: true, cancellationToken));
        var code = (request.Code ?? string.Empty).Trim();
        if (!KeyPattern().IsMatch(code) || code.Length > CodeMaxLength)
        {
            return ServiceResult<ProfileTemplateDetailDto>.Invalid(ErrorCodes.ValidationFailed, "Use lowercase letters, numbers and underscores for the code.");
        }

        if (index.Catalog.Templates.Any(t => t.Code == code))
        {
            return ServiceResult<ProfileTemplateDetailDto>.Conflict(ProfileErrorCodes.TemplateCodeTaken, "That template code is already used.");
        }

        ProfileTemplate? source = null;
        if (request.CopyFromId is { } copyFromId && (source = index.Template(copyFromId)) is null)
        {
            return ServiceResult<ProfileTemplateDetailDto>.NotFound();
        }

        var sectionIds = source is null ? request.SectionIds : ProfileCatalogIndex.TopSectionIds(source);
        var scope = await CheckTemplateAsync(index, request, sectionIds, cancellationToken);
        if (scope.Failure is { } failure)
        {
            return failure;
        }

        var template = new ProfileTemplate
        {
            Id = Guid.NewGuid(),
            Code = code,
            Version = 1,
            Status = PublishStatus.Draft,
        };
        Apply(template, request, scope.TermId, scope.InstitutionId);
        SyncSections(template, sectionIds);
        _profiles.AddTemplate(template);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReloadAsync(template.Id, cancellationToken);
    }

    public async Task<ServiceResult<ProfileTemplateDetailDto>> UpdateAsync(Guid id, SaveProfileTemplateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: true, cancellationToken));
        if (index.Template(id) is not { } template)
        {
            return ServiceResult<ProfileTemplateDetailDto>.NotFound();
        }

        if (template.Status != PublishStatus.Draft)
        {
            return ServiceResult<ProfileTemplateDetailDto>.Conflict(ProfileErrorCodes.TemplateNotDraft, "Only a draft template can be changed.");
        }

        var scope = await CheckTemplateAsync(index, request, request.SectionIds, cancellationToken);
        if (scope.Failure is { } failure)
        {
            return failure;
        }

        Apply(template, request, scope.TermId, scope.InstitutionId);
        SyncSections(template, request.SectionIds);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReloadAsync(template.Id, cancellationToken);
    }

    public async Task<ServiceResult<ProfileTemplateDetailDto>> NewVersionAsync(Guid id, CancellationToken cancellationToken)
    {
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: true, cancellationToken));
        if (index.Template(id) is not { } template)
        {
            return ServiceResult<ProfileTemplateDetailDto>.NotFound();
        }

        if (index.DraftOf(template.Code) is not null)
        {
            return ServiceResult<ProfileTemplateDetailDto>.Conflict(ProfileErrorCodes.TemplateDraftExists, "A draft of this template already exists.");
        }

        var draft = new ProfileTemplate
        {
            Id = Guid.NewGuid(),
            Code = template.Code,
            Name = template.Name,
            Description = template.Description,
            Purpose = template.Purpose,
            Audience = template.Audience,
            TermId = template.TermId,
            InstitutionId = template.InstitutionId,
            Version = index.Catalog.Templates.Where(t => t.Code == template.Code).Max(t => t.Version) + 1,
            Status = PublishStatus.Draft,
        };
        SyncSections(draft, ProfileCatalogIndex.TopSectionIds(template));
        _profiles.AddTemplate(draft);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReloadAsync(draft.Id, cancellationToken);
    }

    public async Task<ServiceResult<IReadOnlyList<ProfileTemplateProblemDto>>> ValidateAsync(Guid id, CancellationToken cancellationToken)
    {
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        return index.Template(id) is not { } template
            ? ServiceResult<IReadOnlyList<ProfileTemplateProblemDto>>.NotFound()
            : ServiceResult<IReadOnlyList<ProfileTemplateProblemDto>>.Ok(await ProblemsAsync(index, template, cancellationToken));
    }

    public async Task<ServiceResult<ProfileTemplateDetailDto>> PublishAsync(Guid id, ReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: true, cancellationToken));
        if (index.Template(id) is not { } template)
        {
            return ServiceResult<ProfileTemplateDetailDto>.NotFound();
        }

        if (template.Status != PublishStatus.Draft)
        {
            return ServiceResult<ProfileTemplateDetailDto>.Conflict(ProfileErrorCodes.TemplateNotDraft, "Only a draft template can be published.");
        }

        if (!ReasonRules.IsValid(request.Reason))
        {
            return ServiceResult<ProfileTemplateDetailDto>.Invalid(ErrorCodes.ReasonRequired, "Enter a reason.");
        }

        var problems = await ProblemsAsync(index, template, cancellationToken);
        if (problems.Count > 0)
        {
            return ServiceResult<ProfileTemplateDetailDto>.Invalid(
                ProfileErrorCodes.TemplateInvalid, "The template has problems.", new ProfileTemplateProblemsDto(problems));
        }

        var reason = request.Reason.Trim();
        var previous = index.Catalog.Templates.Where(t => t.Status == PublishStatus.Published && SameScope(t, template)).ToList();
        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // The filtered unique index allows one Published template per scope, so the old one is retired first.
            if (previous.Count > 0)
            {
                previous.ForEach(t => t.Status = PublishStatus.Retired);
                _auditContext.Reason = reason;
                await _unitOfWork.SaveChangesAsync(ct);
            }

            template.Status = PublishStatus.Published;
            template.PublishedAt = _clock.UtcNow;
            template.PublishedByUserName = _currentUser.UserName;
            _auditContext.Reason = reason;
            await _unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);
        return await ReloadAsync(template.Id, cancellationToken);
    }

    public async Task<ServiceResult<ProfileTemplateDetailDto>> RetireAsync(Guid id, ReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: true, cancellationToken));
        if (index.Template(id) is not { } template)
        {
            return ServiceResult<ProfileTemplateDetailDto>.NotFound();
        }

        if (template.Status != PublishStatus.Published)
        {
            return ServiceResult<ProfileTemplateDetailDto>.Conflict(ErrorCodes.ValidationFailed, "Only the published version can be retired.");
        }

        if (template is { Purpose: ProfileTemplatePurpose.Profile, Audience: ProfileAudience.Student, TermId: null })
        {
            return ServiceResult<ProfileTemplateDetailDto>.Conflict(ProfileErrorCodes.TemplateLastDefault, "Students always need a default profile template.");
        }

        if (!ReasonRules.IsValid(request.Reason))
        {
            return ServiceResult<ProfileTemplateDetailDto>.Invalid(ErrorCodes.ReasonRequired, "Enter a reason.");
        }

        template.Status = PublishStatus.Retired;
        _auditContext.Reason = request.Reason.Trim();
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReloadAsync(template.Id, cancellationToken);
    }

    public async Task<ServiceResult<IReadOnlyList<AuditEntryDto>>> GetHistoryAsync(Guid id, CancellationToken cancellationToken)
    {
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        if (index.Template(id) is not { } template || !VisibleToCaller()(template))
        {
            return ServiceResult<IReadOnlyList<AuditEntryDto>>.NotFound();
        }

        // Every version of the code, their placements, the sections they place (with sub-sections) and those sections' questions.
        var versions = index.Catalog.Templates.Where(t => t.Code == template.Code).ToList();
        var sections = versions.SelectMany(index.SectionsInOrder).DistinctBy(s => s.Id).ToList();
        var ids = new HashSet<Guid>();
        ids.UnionWith(versions.Select(t => t.Id));
        ids.UnionWith(versions.SelectMany(t => t.Sections.Select(p => p.Id)));
        ids.UnionWith(sections.Select(s => s.Id));
        ids.UnionWith(sections.SelectMany(s => s.Questions.Select(p => p.Id)));
        ids.UnionWith(sections.SelectMany(s => s.Questions.Select(p => p.QuestionId)));
        return ServiceResult<IReadOnlyList<AuditEntryDto>>.Ok(await _profiles.GetHistoryAsync(ids, HistoryMax, cancellationToken));
    }

    public async Task<ServiceResult<ProfileFormDto>> PreviewAsync(Guid id, Guid? studentId, string? language, CancellationToken cancellationToken)
    {
        var preview = await LoadPreviewAsync(id, studentId, cancellationToken);
        if (preview is null)
        {
            return ServiceResult<ProfileFormDto>.NotFound();
        }

        var form = ProfileFormBuilder.Build(
            preview.Index, preview.Template, preview.Student, preview.Categories, language, _clock.EasternToday, PreviewOptions());
        return ServiceResult<ProfileFormDto>.Ok(form);
    }

    public async Task<ServiceResult<PreviewCheckDto>> PreviewCheckAsync(Guid id, PreviewCheckRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var entries = request.Entries ?? new Dictionary<string, IReadOnlyList<PreviewCheckEntry>>();
        if (entries.Values.Any(list => list is null || list.Count > ProfileLibraryService.MaxEntriesLimit || list.Any(e => e is null || string.IsNullOrWhiteSpace(e.Id))))
        {
            return ServiceResult<PreviewCheckDto>.Invalid(
                ErrorCodes.ValidationFailed, $"Send at most {ProfileLibraryService.MaxEntriesLimit} entries per section, each with an id.");
        }

        var preview = await LoadPreviewAsync(id, request.StudentId, cancellationToken);
        if (preview is null)
        {
            return ServiceResult<PreviewCheckDto>.NotFound();
        }

        static IReadOnlyDictionary<string, object?> Plain(IReadOnlyDictionary<string, System.Text.Json.JsonElement>? values) =>
            (values ?? new Dictionary<string, System.Text.Json.JsonElement>())
                .ToDictionary(v => v.Key, v => ProfileValues.FromJson(v.Value), StringComparer.Ordinal);

        var overlay = new ProfileFormOverlay(
            Plain(request.Values),
            entries.ToDictionary(
                e => e.Key,
                e => (IReadOnlyList<ProfileFormEntryValues>)e.Value.Select(entry => new ProfileFormEntryValues(entry.Id, Plain(entry.Values))).ToList(),
                StringComparer.Ordinal));
        var today = _clock.EasternToday;
        var model = ProfileFormBuilder.Compose(
            preview.Index, preview.Template, preview.Student, preview.Categories, ProfileFormBuilder.Language(request.Lang), today, PreviewOptions(), overlay);
        return ServiceResult<PreviewCheckDto>.Ok(ProfileFormChecker.Check(model, today));
    }

    /// <summary>The template, student and choices a preview needs; null when outside the caller's scope (404).</summary>
    private async Task<PreviewSource?> LoadPreviewAsync(Guid id, Guid? studentId, CancellationToken cancellationToken)
    {
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        var institutionScope = ConsoleCaller.InstitutionScope(_currentUser);
        if (index.Template(id) is not { } template || !VisibleToCaller()(template) || (institutionScope is not null && studentId is not null))
        {
            return null;
        }

        Models.Profiles.StudentFormData? student = null;
        if (studentId is { } sid && (student = await _profiles.GetStudentFormDataAsync(sid, cancellationToken)) is null)
        {
            return null;
        }

        return new PreviewSource(index, template, student, await _reference.GetChoiceCategoriesAsync(cancellationToken));
    }

    /// <summary>
    /// The console preview is a staff form: DHE staff also see Hidden questions; institution users see neither Hidden
    /// questions nor questions kept from colleges.
    /// </summary>
    private ProfileFormOptions PreviewOptions()
    {
        var college = ConsoleCaller.InstitutionScope(_currentUser) is not null;
        return new ProfileFormOptions(HideDheOnly: college, IncludeHidden: !college);
    }

    private sealed record PreviewSource(
        ProfileCatalogIndex Index,
        ProfileTemplate Template,
        Models.Profiles.StudentFormData? Student,
        IReadOnlyList<Models.Profiles.ChoiceCategoryView> Categories);

    private Func<ProfileTemplate, bool> VisibleToCaller()
    {
        var scope = ConsoleCaller.InstitutionScope(_currentUser);
        return template => scope is null
            || (template.Purpose == ProfileTemplatePurpose.ClaimQuestions && template.Status == PublishStatus.Published && template.InstitutionId == scope);
    }

    private ProfileTemplateDetailDto Detail(ProfileCatalogIndex index, ProfileTemplate template) =>
        index.ToDetail(template, ActionsFor(index, template), VisibleToCaller(), hideDheOnly: ConsoleCaller.InstitutionScope(_currentUser) is not null);

    private async Task<ServiceResult<ProfileTemplateDetailDto>> ReloadAsync(Guid id, CancellationToken cancellationToken)
    {
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        return ServiceResult<ProfileTemplateDetailDto>.Ok(Detail(index, index.Template(id)!));
    }

    private IReadOnlyList<ActionStateDto> ActionsFor(ProfileCatalogIndex index, ProfileTemplate template)
    {
        var editor = ConsoleCaller.IsAdministrator(_currentUser);
        var isDraft = template.Status == PublishStatus.Draft;
        var isPublished = template.Status == PublishStatus.Published;
        var draft = index.DraftOf(template.Code);
        string? Why(string? otherwise) => editor ? otherwise : NoEditor;
        return
        [
            new("Edit", editor && isDraft, Why(isDraft ? null : "Create a new version first.")),
            new("NewVersion", editor && draft is null, Why(draft is null ? null : $"Version {draft.Version} is already a draft.")),
            new("Publish", editor && isDraft, Why(isDraft ? null : "Only a draft can be published.")),
            new("Retire", editor && isPublished, Why(isPublished ? null : "Only the published version can be retired.")),
        ];
    }

    private async Task<IReadOnlyList<ProfileTemplateProblemDto>> ProblemsAsync(ProfileCatalogIndex index, ProfileTemplate template, CancellationToken cancellationToken)
    {
        var categories = await _reference.GetChoiceCategoriesAsync(cancellationToken);
        var withChoices = categories.Where(c => c.Choices.Count > 0).Select(c => c.Code).ToHashSet(StringComparer.Ordinal);
        return ProfileTemplateProblems.Find(index, template, withChoices);
    }

    private async Task<(ServiceResult<ProfileTemplateDetailDto>? Failure, Guid? TermId, Guid? InstitutionId)> CheckTemplateAsync(
        ProfileCatalogIndex index, SaveProfileTemplateRequest request, IReadOnlyList<Guid> sectionIds, CancellationToken cancellationToken)
    {
        static (ServiceResult<ProfileTemplateDetailDto>?, Guid?, Guid?) Fail(string message) =>
            (ServiceResult<ProfileTemplateDetailDto>.Invalid(ErrorCodes.ValidationFailed, message), null, null);

        var name = request.Name?.Trim() ?? string.Empty;
        if (name.Length == 0 || name.Length > NameMaxLength)
        {
            return Fail($"Enter a name of {NameMaxLength} characters or fewer.");
        }

        if (!Enum.IsDefined(request.Purpose) || !Enum.IsDefined(request.Audience))
        {
            return Fail("Choose the purpose and who answers it.");
        }

        if (request.Purpose == ProfileTemplatePurpose.ClaimQuestions && request.Audience != ProfileAudience.Student)
        {
            return Fail("Claim questions are always for students.");
        }

        var institutionCode = string.IsNullOrWhiteSpace(request.InstitutionCode) ? null : request.InstitutionCode.Trim();
        if (institutionCode is not null && request.Purpose != ProfileTemplatePurpose.ClaimQuestions)
        {
            return Fail("Only claim questions can be for one college.");
        }

        Guid? institutionId = null;
        if (institutionCode is not null && (institutionId = await _reference.FindInstitutionIdAsync(institutionCode, cancellationToken)) is null)
        {
            return Fail("Unknown college.");
        }

        var termCode = string.IsNullOrWhiteSpace(request.TermCode) ? null : request.TermCode.Trim();
        Guid? termId = null;
        if (termCode is not null && (termId = await _reference.FindTermIdAsync(termCode, cancellationToken)) is null)
        {
            return Fail("Unknown term.");
        }

        var unique = sectionIds.Distinct().Count() == sectionIds.Count;
        var valid = sectionIds.All(sid => index.Section(sid) is { ParentSectionId: null });
        if (!unique || !valid)
        {
            return Fail("Place each top-level section once.");
        }

        return (null, termId, institutionId);
    }

    private static void Apply(ProfileTemplate template, SaveProfileTemplateRequest request, Guid? termId, Guid? institutionId)
    {
        template.Name = request.Name.Trim();
        template.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        template.Purpose = request.Purpose;
        template.Audience = request.Audience;
        template.TermId = termId;
        template.InstitutionId = institutionId;
    }

    /// <summary>Makes the template's top-level placements exactly <paramref name="sectionIds"/>, in that order.</summary>
    private void SyncSections(ProfileTemplate template, IReadOnlyList<Guid> sectionIds)
    {
        foreach (var dropped in template.Sections.Where(p => !sectionIds.Contains(p.SectionId)).ToList())
        {
            template.Sections.Remove(dropped);
            _profiles.RemoveTemplatePlacement(dropped);
        }

        for (var i = 0; i < sectionIds.Count; i++)
        {
            var placement = template.Sections.FirstOrDefault(p => p.SectionId == sectionIds[i]);
            if (placement is null)
            {
                template.Sections.Add(new ProfileTemplateSection { TemplateId = template.Id, SectionId = sectionIds[i], SortOrder = i + 1 });
            }
            else if (placement.SortOrder != i + 1)
            {
                placement.SortOrder = i + 1;
            }
        }
    }

    private static bool SameScope(ProfileTemplate a, ProfileTemplate b) =>
        a.Purpose == b.Purpose && a.Audience == b.Audience && a.TermId == b.TermId && a.InstitutionId == b.InstitutionId;

    [GeneratedRegex("^[a-z][a-z0-9_]*$")]
    internal static partial Regex KeyPattern();
}
