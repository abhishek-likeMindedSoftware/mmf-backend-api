using System.Text.RegularExpressions;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Profiles;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.ClaimForms;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.ClaimForms;

/// <inheritdoc cref="IClaimFormService"/>
public sealed partial class ClaimFormService : IClaimFormService
{
    public const string OutOfDate = "CLAIM_FORM_OUT_OF_DATE";
    public const string NoOwnForm = "CLAIM_FORM_NO_OWN_FORM";
    public const string NoDraft = "CLAIM_FORM_NO_DRAFT";

    private const int HistoryMax = 200;
    private const int LabelMin = 3;
    private const int LabelMax = 200;
    private const int HelpMax = 500;
    private const int KeyBaseMax = 40;
    private const string Separator = "__";

    private static readonly ProfileFieldType[] AddableTypes =
    [
        ProfileFieldType.ShortText, ProfileFieldType.LongText, ProfileFieldType.YesNo, ProfileFieldType.SingleChoice, ProfileFieldType.MultiChoice,
        ProfileFieldType.Number, ProfileFieldType.Date, ProfileFieldType.Email, ProfileFieldType.Phone, ProfileFieldType.Toggle,
    ];

    private readonly IProfileRepository _profiles;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly IClock _clock;

    public ClaimFormService(IProfileRepository profiles, IUnitOfWork unitOfWork, ICurrentUser currentUser, IAuditContext auditContext, IClock clock)
    {
        _profiles = profiles;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _clock = clock;
    }

    // ---------- reading ----------

    public async Task<ServiceResult<IReadOnlyList<ClaimFormSummaryDto>>> ListAsync(CancellationToken cancellationToken)
    {
        var scope = ConsoleCaller.InstitutionScope(_currentUser);
        var institutions = await _profiles.GetParticipatingInstitutionsAsync(scope, cancellationToken);
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        var rows = institutions.Select(i =>
        {
            var own = PublishedFor(index, i.Id);
            var draft = DraftFor(index, i.Id);
            return new ClaimFormSummaryDto(i.Id, i.Name, i.ShortName, own is null, draft is not null, (own ?? PublishedFor(index, null))?.Version ?? 0);
        }).ToList();

        // DHE staff also open the standard form itself, first in the list; a college user only sees their own college.
        if (scope is null)
        {
            var standard = FormOwner.Standard;
            rows.Insert(0, new ClaimFormSummaryDto(
                ClaimFormIds.Standard, standard.Name, standard.ShortName, UsesStandardForm: false,
                DraftFor(index, null) is not null, PublishedFor(index, null)?.Version ?? 0));
        }

        return ServiceResult<IReadOnlyList<ClaimFormSummaryDto>>.Ok(rows);
    }

    public async Task<ServiceResult<ClaimFormDto>> GetAsync(Guid institutionId, CancellationToken cancellationToken)
    {
        if (Denied(institutionId, write: false) is { } denied) return denied;
        return await ReloadAsync(institutionId, cancellationToken);
    }

    public async Task<ClaimFormChoice?> ResolveAsync(Guid institutionId, CancellationToken cancellationToken)
    {
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        var own = PublishedFor(index, institutionId);
        var chosen = own ?? PublishedFor(index, null);
        return chosen is null ? null : new ClaimFormChoice(chosen.Id, chosen.Version, own is null);
    }

    public async Task<ServiceResult<IReadOnlyList<AuditEntryDto>>> GetHistoryAsync(Guid institutionId, CancellationToken cancellationToken)
    {
        if (Denied(institutionId, write: false) is not null) return ServiceResult<IReadOnlyList<AuditEntryDto>>.NotFound();
        var ownerId = institutionId == ClaimFormIds.Standard ? null : (Guid?)institutionId;
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        var templates = index.Catalog.Templates.Where(t => IsClaimForm(t) && t.InstitutionId == ownerId).ToList();
        var ids = new HashSet<Guid>(templates.Select(t => t.Id));
        foreach (var template in templates)
        {
            ids.UnionWith(template.Sections.Select(p => p.Id));
            foreach (var section in template.Sections.Select(p => SectionOf(index, p)).OfType<ProfileSection>())
            {
                ids.Add(section.Id);
                ids.UnionWith(section.Questions.Select(p => p.Id));
                ids.UnionWith(section.Questions.Select(p => p.QuestionId).Where(q => index.Question(q)?.OwnerInstitutionId == ownerId));
            }
        }

        return ServiceResult<IReadOnlyList<AuditEntryDto>>.Ok(await _profiles.GetHistoryAsync(ids, HistoryMax, cancellationToken));
    }

    // ---------- editing ----------

    public async Task<ServiceResult<ClaimFormDto>> CustomizeAsync(Guid institutionId, CancellationToken cancellationToken)
    {
        if (Denied(institutionId, write: true) is { } denied) return denied;
        var index = await LoadForUpdateAsync(cancellationToken);
        var institution = await FindOwnerAsync(institutionId, cancellationToken);
        if (institution is null) return ServiceResult<ClaimFormDto>.NotFound();

        var step = EnsureDraft(index, institution, baseVersion: null, "Opened a draft of the claim questions.");
        if (step.Failure is not null) return step.Failure;
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReloadAsync(institutionId, cancellationToken);
    }

    public async Task<ServiceResult<ClaimFormDto>> AddQuestionAsync(Guid institutionId, SaveClaimQuestionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Denied(institutionId, write: true) is { } denied) return denied;
        if (Validate(request, adding: true) is { } invalid) return invalid;

        var index = await LoadForUpdateAsync(cancellationToken);
        var institution = await FindOwnerAsync(institutionId, cancellationToken);
        if (institution is null) return ServiceResult<ClaimFormDto>.NotFound();
        var step = EnsureDraft(index, institution, request.BaseVersion, request.Note ?? $"Added the question \"{request.Label.Trim()}\".");
        if (step.Draft is not { } draft) return step.Failure!;

        var section = draft.Sections.OrderBy(p => p.SortOrder).Select(p => SectionOf(index, p)).OfType<ProfileSection>().FirstOrDefault()
            ?? AddSection(index, draft, institution, "extra", "Questions from your college", 1);
        var question = new ProfileQuestion
        {
            Id = Guid.NewGuid(),
            QuestionKey = NewKey(index, KeyBase(request.Label), institution),
            Label = request.Label.Trim(),
            HelpText = Clean(request.HelpText),
            FieldType = request.FieldType,
            ChoiceCategory = request.FieldType is ProfileFieldType.SingleChoice or ProfileFieldType.MultiChoice ? request.ChoiceCategory!.Trim() : null,
            IncludeInDelivery = request.IncludeInDelivery,
            OwnerInstitutionId = institution.InstitutionId,
        };
        _profiles.AddQuestion(question);
        var next = section.Questions.Select(p => p.SortOrder).DefaultIfEmpty(0).Max() + 1;
        section.Questions.Add(new ProfileSectionQuestion { SectionId = section.Id, QuestionId = question.Id, SortOrder = next, IsRequired = request.IsRequired });
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReloadAsync(institutionId, cancellationToken);
    }

    public async Task<ServiceResult<ClaimFormDto>> UpdateQuestionAsync(
        Guid institutionId, Guid questionId, SaveClaimQuestionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Denied(institutionId, write: true) is { } denied) return denied;
        if (Validate(request, adding: false) is { } invalid) return invalid;

        var index = await LoadForUpdateAsync(cancellationToken);
        var institution = await FindOwnerAsync(institutionId, cancellationToken);
        if (institution is null) return ServiceResult<ClaimFormDto>.NotFound();
        var step = EnsureDraft(index, institution, request.BaseVersion, request.Note ?? "Changed a claim question.");
        if (step.Draft is not { } draft) return step.Failure!;

        var found = Find(index, draft, questionId);
        if (found.Placement is not { } placement || index.Question(questionId) is not { } question)
        {
            return ServiceResult<ClaimFormDto>.NotFound();
        }

        var wording = request.Label.Trim() != question.Label || Clean(request.HelpText) != question.HelpText || request.IncludeInDelivery != question.IncludeInDelivery;
        if (wording)
        {
            // A global question is never edited, and a question an older version still uses is never changed under it: this college gets its own copy.
            var target = question;
            if (question.OwnerInstitutionId != institution.InstitutionId || UsedByOtherForms(index, draft, question.Id))
            {
                target = CopyQuestion(index, question, institution);
                RewriteRules(draft, index, question.QuestionKey, target.QuestionKey);
                placement.QuestionId = target.Id;
            }

            target.Label = request.Label.Trim();
            target.HelpText = Clean(request.HelpText);
            target.IncludeInDelivery = request.IncludeInDelivery;
        }

        placement.IsRequired = request.IsRequired;
        placement.IsActive = request.IsActive;
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReloadAsync(institutionId, cancellationToken);
    }

    public async Task<ServiceResult<ClaimFormDto>> RemoveQuestionAsync(Guid institutionId, Guid questionId, ClaimFormNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Denied(institutionId, write: true) is { } denied) return denied;
        var index = await LoadForUpdateAsync(cancellationToken);
        var institution = await FindOwnerAsync(institutionId, cancellationToken);
        if (institution is null) return ServiceResult<ClaimFormDto>.NotFound();
        var step = EnsureDraft(index, institution, request.BaseVersion, request.Note ?? "Removed a claim question.");
        if (step.Draft is not { } draft) return step.Failure!;

        if (Find(index, draft, questionId).Placement is not { } placement) return ServiceResult<ClaimFormDto>.NotFound();
        placement.IsActive = false;
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReloadAsync(institutionId, cancellationToken);
    }

    public async Task<ServiceResult<ClaimFormDto>> PublishAsync(Guid institutionId, ReasonRequest request, int? baseVersion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Denied(institutionId, write: true) is { } denied) return denied;
        if (!ReasonRules.IsValid(request.Reason)) return ServiceResult<ClaimFormDto>.Invalid(ErrorCodes.ReasonRequired, "Enter a reason.");

        var index = await LoadForUpdateAsync(cancellationToken);
        var ownerId = OwnerIdOf(institutionId);
        var draft = DraftFor(index, ownerId);
        if (draft is null) return ServiceResult<ClaimFormDto>.Conflict(NoDraft, "There is no draft to publish.");
        if (baseVersion is { } v && v != draft.Version) return StaleDraft();

        var reason = request.Reason.Trim();
        var previous = index.Catalog.Templates.Where(t => IsClaimForm(t) && t.InstitutionId == ownerId && t.Status == PublishStatus.Published).ToList();
        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // One Published form per college: the old one is retired first.
            if (previous.Count > 0)
            {
                previous.ForEach(t => t.Status = PublishStatus.Retired);
                _auditContext.Reason = reason;
                await _unitOfWork.SaveChangesAsync(ct);
            }

            draft.Status = PublishStatus.Published;
            draft.PublishedAt = _clock.UtcNow;
            draft.PublishedByUserName = _currentUser.UserName;
            _auditContext.Reason = reason;
            await _unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);
        return await ReloadAsync(institutionId, cancellationToken);
    }

    public async Task<ServiceResult<ClaimFormDto>> DiscardDraftAsync(Guid institutionId, CancellationToken cancellationToken)
    {
        if (Denied(institutionId, write: true) is { } denied) return denied;
        var index = await LoadForUpdateAsync(cancellationToken);
        var draft = DraftFor(index, OwnerIdOf(institutionId));
        if (draft is null) return ServiceResult<ClaimFormDto>.Conflict(NoDraft, "There is no draft to discard.");

        draft.Status = PublishStatus.Retired;
        _auditContext.Reason = "Discarded the draft of the claim questions.";
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReloadAsync(institutionId, cancellationToken);
    }

    public async Task<ServiceResult<ClaimFormDto>> ResetToStandardAsync(Guid institutionId, ReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Denied(institutionId, write: true) is { } denied) return denied;
        if (!ReasonRules.IsValid(request.Reason)) return ServiceResult<ClaimFormDto>.Invalid(ErrorCodes.ReasonRequired, "Enter a reason.");

        if (institutionId == ClaimFormIds.Standard)
        {
            return ServiceResult<ClaimFormDto>.Conflict(NoOwnForm, "The DHE standard form is the one colleges are reset to. Change its questions instead.");
        }

        var index = await LoadForUpdateAsync(cancellationToken);
        var own = index.Catalog.Templates
            .Where(t => IsClaimForm(t) && t.InstitutionId == institutionId && (t.Status == PublishStatus.Published || t.Status == PublishStatus.Draft))
            .ToList();
        if (own.Count == 0) return ServiceResult<ClaimFormDto>.Conflict(NoOwnForm, "This college already uses the DHE standard form.");

        own.ForEach(t => t.Status = PublishStatus.Retired);
        _auditContext.Reason = $"Reset to DHE standard: {request.Reason.Trim()}";
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReloadAsync(institutionId, cancellationToken);
    }

    // ---------- whose form ----------

    /// <summary>
    /// The owner of a form: a college, or DHE itself for the standard form every college without its own form uses. The standard form is
    /// a template with no college, so its questions and sections have no owner college either (they stay global).
    /// </summary>
    private sealed record FormOwner(Guid? InstitutionId, string Code, string Name, string ShortName)
    {
        public static readonly FormOwner Standard = new(null, "dhe", "DHE standard form", "DHE");

        public bool IsStandard => InstitutionId is null;
    }

    private static Guid? OwnerIdOf(Guid institutionId) => institutionId == ClaimFormIds.Standard ? null : institutionId;

    private async Task<FormOwner?> FindOwnerAsync(Guid institutionId, CancellationToken cancellationToken)
    {
        if (institutionId == ClaimFormIds.Standard) return FormOwner.Standard;
        var institution = await _profiles.FindInstitutionAsync(institutionId, cancellationToken);
        return institution is null ? null : new FormOwner(institution.Id, institution.Code, institution.Name, institution.ShortName);
    }

    // ---------- rules ----------

    /// <summary>Another college is a 404. Only a Program Administrator, or the college's own Institution User, may change a form. Only a Program Administrator changes the DHE standard.</summary>
    private ServiceResult<ClaimFormDto>? Denied(Guid institutionId, bool write)
    {
        var scope = ConsoleCaller.InstitutionScope(_currentUser);
        // The standard form belongs to DHE: a college user is told it is not there (they see and change only their own college).
        if (scope is not null && (institutionId == ClaimFormIds.Standard || scope != institutionId)) return ServiceResult<ClaimFormDto>.NotFound();
        if (write && scope is null && !ConsoleCaller.IsAdministrator(_currentUser))
        {
            return ServiceResult<ClaimFormDto>.Forbidden("Only a Program Administrator or the college can change this form.");
        }

        return null;
    }

    private static ServiceResult<ClaimFormDto> StaleDraft() =>
        ServiceResult<ClaimFormDto>.Conflict(OutOfDate, "This form changed while you were editing. Reload to see the latest version, then make your change again.");

    private static ServiceResult<ClaimFormDto>? Validate(SaveClaimQuestionRequest request, bool adding)
    {
        var label = (request.Label ?? string.Empty).Trim();
        var errors = new Dictionary<string, string[]>();
        if (label.Length is < LabelMin or > LabelMax) errors["label"] = [$"Write the question in {LabelMin} to {LabelMax} characters."];
        if ((request.HelpText ?? string.Empty).Trim().Length > HelpMax) errors["helpText"] = [$"Help text can be up to {HelpMax} characters."];
        if (adding)
        {
            if (!AddableTypes.Contains(request.FieldType)) errors["fieldType"] = ["Choose a simple answer type."];
            if (request.FieldType is ProfileFieldType.SingleChoice or ProfileFieldType.MultiChoice && string.IsNullOrWhiteSpace(request.ChoiceCategory))
            {
                errors["choiceCategory"] = ["Choose which list of choices to use."];
            }
        }

        return errors.Count == 0 ? null : ServiceResult<ClaimFormDto>.ValidationFailed(errors);
    }

    private static bool IsClaimForm(ProfileTemplate t) =>
        t.Purpose == ProfileTemplatePurpose.ClaimQuestions && t.Audience == ProfileAudience.Student && t.TermId is null;

    private static ProfileTemplate? PublishedFor(ProfileCatalogIndex index, Guid? institutionId) =>
        index.Catalog.Templates.FirstOrDefault(t => IsClaimForm(t) && t.Status == PublishStatus.Published && t.InstitutionId == institutionId);

    private static ProfileTemplate? DraftFor(ProfileCatalogIndex index, Guid? institutionId) =>
        index.Catalog.Templates.FirstOrDefault(t => IsClaimForm(t) && t.Status == PublishStatus.Draft && t.InstitutionId == institutionId);

    // ---------- copy on first edit ----------

    private readonly record struct DraftStep(ProfileTemplate? Draft, ServiceResult<ClaimFormDto>? Failure);

    /// <summary>
    /// The college's open draft. With none, a draft is made as a copy of the form the college uses now (its own, else the global one):
    /// the sections are copied for the college; the questions stay shared until the college changes their wording.
    /// A caller who loaded a draft that is gone now (<paramref name="baseVersion"/> set, no draft) is told the form changed.
    /// </summary>
    private DraftStep EnsureDraft(ProfileCatalogIndex index, FormOwner institution, int? baseVersion, string reason)
    {
        var existing = DraftFor(index, institution.InstitutionId);
        if (existing is not null)
        {
            if (baseVersion is { } v && v != existing.Version) return new DraftStep(null, StaleDraft());
            _auditContext.Reason = reason;
            return new DraftStep(existing, null);
        }

        if (baseVersion is not null) return new DraftStep(null, StaleDraft());

        var own = PublishedFor(index, institution.InstitutionId);
        var source = own ?? PublishedFor(index, null);
        if (source is null) return new DraftStep(null, ServiceResult<ClaimFormDto>.NotFound("The DHE standard claim form is not set up yet."));

        var code = index.Catalog.Templates.Where(t => IsClaimForm(t) && t.InstitutionId == institution.InstitutionId).Select(t => t.Code).FirstOrDefault()
            ?? $"claim_{institution.Code.ToLowerInvariant()}";
        var version = index.Catalog.Templates.Where(t => t.Code == code).Select(t => t.Version).DefaultIfEmpty(0).Max() + 1;
        var draft = new ProfileTemplate
        {
            Id = Guid.NewGuid(),
            Code = code,
            Name = institution.IsStandard ? "DHE standard claim questions" : $"{institution.ShortName} claim questions",
            Description = institution.IsStandard
                ? "Asked when a student claims a spot at a college that has no questions of its own."
                : $"Asked when a student claims a spot at {institution.ShortName}.",
            Purpose = ProfileTemplatePurpose.ClaimQuestions,
            Audience = ProfileAudience.Student,
            InstitutionId = institution.InstitutionId,
            Version = version,
            Status = PublishStatus.Draft,
        };
        foreach (var placement in source.Sections.OrderBy(p => p.SortOrder))
        {
            if (index.Section(placement.SectionId) is not { } sourceSection) continue;
            var copy = AddSection(index, draft, institution, SectionBase(sourceSection.SectionKey), sourceSection.Title, placement.SortOrder);
            copy.Description = sourceSection.Description;
            copy.RulesJson = sourceSection.RulesJson;
            copy.TranslationsJson = sourceSection.TranslationsJson;
            foreach (var question in sourceSection.Questions.OrderBy(q => q.SortOrder))
            {
                copy.Questions.Add(new ProfileSectionQuestion
                {
                    SectionId = copy.Id, QuestionId = question.QuestionId, SortOrder = question.SortOrder, IsRequired = question.IsRequired,
                    RulesJson = question.RulesJson, IsActive = question.IsActive,
                });
            }
        }

        _profiles.AddTemplate(draft);
        _auditContext.Reason = reason;
        return new DraftStep(draft, null);
    }

    private ProfileSection AddSection(ProfileCatalogIndex index, ProfileTemplate draft, FormOwner institution, string baseKey, string title, int sortOrder)
    {
        var section = new ProfileSection
        {
            Id = Guid.NewGuid(),
            SectionKey = NewSectionKey(index, baseKey, institution, draft.Version),
            Title = title,
            SortOrder = sortOrder,
            OwnerInstitutionId = institution.InstitutionId,
        };
        _profiles.AddSection(section);
        draft.Sections.Add(new ProfileTemplateSection { TemplateId = draft.Id, SectionId = section.Id, Section = section, SortOrder = sortOrder });
        return section;
    }

    private ProfileQuestion CopyQuestion(ProfileCatalogIndex index, ProfileQuestion source, FormOwner institution)
    {
        var copy = new ProfileQuestion
        {
            Id = Guid.NewGuid(),
            QuestionKey = NewKey(index, KeyBase(source.QuestionKey), institution),
            Label = source.Label,
            HelpText = source.HelpText,
            Placeholder = source.Placeholder,
            FieldType = source.FieldType,
            ChoiceCategory = source.ChoiceCategory,
            ConfigJson = source.ConfigJson,
            TranslationsJson = null,
            IncludeInDelivery = source.IncludeInDelivery,
            OwnerInstitutionId = institution.InstitutionId,
        };
        _profiles.AddQuestion(copy);
        return copy;
    }

    /// <summary>Show and require rules point at questions by key, so the college's copy gets the new key in this form.</summary>
    private static void RewriteRules(ProfileTemplate draft, ProfileCatalogIndex index, string oldKey, string newKey)
    {
        foreach (var section in draft.Sections.Select(p => SectionOf(index, p)).OfType<ProfileSection>())
        {
            section.RulesJson = section.RulesJson?.Replace($"answer:{oldKey}\"", $"answer:{newKey}\"", StringComparison.Ordinal);
            foreach (var placement in section.Questions)
            {
                placement.RulesJson = placement.RulesJson?.Replace($"answer:{oldKey}\"", $"answer:{newKey}\"", StringComparison.Ordinal);
            }
        }
    }

    private static (ProfileSection? Section, ProfileSectionQuestion? Placement) Find(ProfileCatalogIndex index, ProfileTemplate draft, Guid questionId)
    {
        foreach (var section in draft.Sections.Select(p => SectionOf(index, p)).OfType<ProfileSection>())
        {
            if (section.Questions.FirstOrDefault(p => p.QuestionId == questionId) is { } placement) return (section, placement);
        }

        return (null, null);
    }

    /// <summary>True when a version other than this draft (published, retired or another college's) still places the question.</summary>
    private static bool UsedByOtherForms(ProfileCatalogIndex index, ProfileTemplate draft, Guid questionId) =>
        index.Catalog.Templates.Where(t => t.Id != draft.Id)
            .SelectMany(t => t.Sections)
            .Select(p => SectionOf(index, p))
            .OfType<ProfileSection>()
            .Any(s => s.Questions.Any(p => p.QuestionId == questionId));

    // ---------- keys ----------

    /// <summary>A section added in this request is not in the loaded catalog yet, so the placement carries it.</summary>
    private static ProfileSection? SectionOf(ProfileCatalogIndex index, ProfileTemplateSection placement) =>
        placement.Section ?? index.Section(placement.SectionId);

    private static string SectionBase(string key) => key.Split(Separator)[0];

    private static string KeyBase(string text)
    {
        var first = text.Split(Separator)[0];
        var slug = NonKey().Replace(first.Trim().ToLowerInvariant(), "_").Trim('_');
        if (slug.Length == 0 || !char.IsLetter(slug[0])) slug = "q_" + slug;
        return slug.Length > KeyBaseMax ? slug[..KeyBaseMax].TrimEnd('_') : slug;
    }

    private static string NewKey(ProfileCatalogIndex index, string baseKey, FormOwner institution)
    {
        var suffix = Separator + institution.Code.ToLowerInvariant();
        var key = baseKey + suffix;
        for (var i = 2; index.Catalog.Questions.Any(q => q.QuestionKey == key); i++)
        {
            key = $"{baseKey}{suffix}{i}";
        }

        return key;
    }

    private static string NewSectionKey(ProfileCatalogIndex index, string baseKey, FormOwner institution, int version)
    {
        var stem = $"{baseKey}{Separator}{institution.Code.ToLowerInvariant()}_v{version}";
        var key = stem;
        for (var i = 2; index.Catalog.Sections.Any(s => s.SectionKey == key); i++) key = $"{stem}_{i}";
        return key;
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonKey();

    // ---------- loading and mapping ----------

    private async Task<ProfileCatalogIndex> LoadForUpdateAsync(CancellationToken cancellationToken) =>
        new(await _profiles.LoadCatalogAsync(forUpdate: true, cancellationToken));

    private async Task<ServiceResult<ClaimFormDto>> ReloadAsync(Guid institutionId, CancellationToken cancellationToken)
    {
        var institution = await FindOwnerAsync(institutionId, cancellationToken);
        if (institution is null) return ServiceResult<ClaimFormDto>.NotFound();

        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        var own = PublishedFor(index, institution.InstitutionId);
        var published = own ?? PublishedFor(index, null);
        var draft = DraftFor(index, institution.InstitutionId);
        var canEdit = ConsoleCaller.IsAdministrator(_currentUser)
            || (!institution.IsStandard && ConsoleCaller.InstitutionScope(_currentUser) == institutionId);
        return ServiceResult<ClaimFormDto>.Ok(new ClaimFormDto(
            institutionId, institution.Name, own is null && !institution.IsStandard,
            published is null ? null : Version(index, published), draft is null ? null : Version(index, draft), canEdit));
    }

    private static ClaimFormVersionDto Version(ProfileCatalogIndex index, ProfileTemplate template)
    {
        var questions = new List<ClaimFormQuestionDto>();
        foreach (var section in template.Sections.OrderBy(p => p.SortOrder).Select(p => SectionOf(index, p)).OfType<ProfileSection>())
        {
            foreach (var placement in section.Questions.OrderBy(q => q.SortOrder))
            {
                if (index.Question(placement.QuestionId) is not { } q) continue;
                questions.Add(new ClaimFormQuestionDto(
                    q.Id, q.QuestionKey, section.Title, q.Label, q.HelpText, q.FieldType, q.ChoiceCategory, placement.IsRequired, placement.IsActive && q.IsActive,
                    q.IncludeInDelivery, q.OwnerInstitutionId is null, !string.IsNullOrWhiteSpace(placement.RulesJson), questions.Count + 1));
            }
        }

        return new ClaimFormVersionDto(template.Id, template.Code, template.Version, template.Status, template.PublishedAt, template.PublishedByUserName, questions);
    }
}
