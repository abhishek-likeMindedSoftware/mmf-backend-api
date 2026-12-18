using System.Text.Json;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Profiles;
using MyMassFuture.Application.Services.Claims;
using MyMassFuture.Application.Services.Profiles;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Records;

/// <inheritdoc cref="IProfileFormService"/>
public sealed class ProfileFormService : IProfileFormService
{
    // The student's own form: DHE-only questions stay visible to them, hidden helper fields do not.
    private static readonly ProfileFormOptions StudentOptions = new(HideDheOnly: false, IncludeHidden: false);

    private readonly IProfileRepository _profiles;
    private readonly IReferenceRepository _reference;
    private readonly IRecordsRepository _records;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public ProfileFormService(
        IProfileRepository profiles, IReferenceRepository reference, IRecordsRepository records, IUnitOfWork unitOfWork, ICurrentUser currentUser, IClock clock)
    {
        _profiles = profiles;
        _reference = reference;
        _records = records;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<ServiceResult<ProfileFormDto>> GetAsync(string? lang, CancellationToken cancellationToken)
    {
        var source = await LoadAsync(cancellationToken);
        if (source.Failure is not null) return ServiceResult<ProfileFormDto>.NotFound(source.Failure, source.Code!);
        var form = ProfileFormBuilder.Build(source.Index!, source.Template!, source.Student, source.Categories!, lang, _clock.EasternToday, StudentOptions);
        return ServiceResult<ProfileFormDto>.Ok(form with { ReadOnly = _currentUser.IsPreview });
    }

    public async Task<ServiceResult<ClaimFormEvaluationDto>> EvaluateAsync(ClaimFormValuesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var source = await LoadAsync(cancellationToken);
        if (source.Failure is not null) return ServiceResult<ClaimFormEvaluationDto>.NotFound(source.Failure, source.Code!);
        return ServiceResult<ClaimFormEvaluationDto>.Ok(Evaluate(source, request).Evaluation);
    }

    public async Task<ServiceResult<ClaimFormEvaluationDto>> SaveAsync(ClaimFormValuesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_currentUser.StudentId is not { } studentId) return ServiceResult<ClaimFormEvaluationDto>.Forbidden();
        if (_currentUser.IsPreview) return ServiceResult<ClaimFormEvaluationDto>.Forbidden("Preview is read only.", ErrorCodes.PreviewReadOnly);
        var source = await LoadAsync(cancellationToken);
        if (source.Failure is not null) return ServiceResult<ClaimFormEvaluationDto>.NotFound(source.Failure, source.Code!);

        var (model, evaluation) = Evaluate(source, request);

        // One card of the form saves on its own: only its section and sub-sections are checked and written.
        HashSet<string>? only = null;
        if (!string.IsNullOrWhiteSpace(request.SectionKey))
        {
            var card = model.Sections.FirstOrDefault(s => s.Section.SectionKey == request.SectionKey);
            if (card is null)
            {
                return ServiceResult<ClaimFormEvaluationDto>.ValidationFailed(
                    new Dictionary<string, string[]> { ["sectionKey"] = ["This section is not on your profile form."] });
            }

            only = ClaimCollegeFormService.Flatten(card).Select(s => s.Section.SectionKey).ToHashSet(StringComparer.Ordinal);
        }

        var failing = evaluation.Errors.Where(e => only is null || only.Contains(e.SectionKey)).ToList();
        if (failing.Count > 0)
        {
            var errors = failing.GroupBy(e => e.QuestionKey, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.SelectMany(e => e.Codes).Distinct().ToArray(), StringComparer.Ordinal);
            return ServiceResult<ClaimFormEvaluationDto>.ValidationFailed(errors, "Check the answers marked below.");
        }

        var now = _clock.UtcNow;
        var stored = source.Student!.Answers;
        var questions = model.Sections.SelectMany(ClaimCollegeFormService.Flatten)
            .Where(s => !s.Section.IsRepeatable && (only is null || only.Contains(s.Section.SectionKey)))
            .SelectMany(s => s.Questions.Select(q => (Section: s, Question: q)))
            // A question tied to a field of the school record changes through the contact, address or correction routes, never here.
            .Where(q => ClaimCollegeFormService.IsInput(q.Question) && q.Question.Source.BoundFieldPolicy is null).ToList();

        foreach (var (section, question) in questions)
        {
            var shown = ProfileRuleEvaluator.IsVisible(section.Rules, model.Facts) && ProfileRuleEvaluator.IsVisible(question.Rules, model.Facts);
            var existing = stored.FirstOrDefault(a => a.QuestionId == question.Source.Id && a.SectionEntryId is null);
            var value = shown ? ProfileValues.Normalize(question.Value) : null;
            if (value is null or "")
            {
                if (existing is not null) _records.RemoveProfileAnswer(existing);
                continue;
            }

            if (existing is null)
            {
                existing = new ProfileAnswer { QuestionId = question.Source.Id, StudentId = studentId };
                _records.AddProfileAnswer(existing);
            }

            ClaimCollegeFormService.Write(existing, question.FieldType, value, now);
        }

        var submission = await _records.FindProfileSubmissionAsync(studentId, source.Template!.Id, cancellationToken);
        if (submission is null)
        {
            submission = new ProfileSubmission { TemplateId = source.Template.Id, StudentId = studentId };
            _records.AddProfileSubmission(submission);
        }

        // The form is complete once nothing anywhere fails; a card saved while another still needs answers leaves it in progress.
        var complete = evaluation.Errors.Count == 0;
        submission.TemplateVersion = source.Template.Version;
        submission.Status = complete ? ProfileSubmissionStatus.Completed : ProfileSubmissionStatus.InProgress;
        if (complete)
        {
            submission.CompletionPercent = 100;
            submission.CompletedAt = now;
        }
        _records.AddEvent(new ClaimEvent { StudentId = studentId, EventType = ClaimEventType.ProfileUpdated, Summary = "You updated your profile answers.", ActorType = ActorType.Student, OccurredAt = now });
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<ClaimFormEvaluationDto>.Ok(evaluation);
    }

    // ---------- building and checking ----------

    private sealed record Source(
        string? Failure, string? Code, ProfileCatalogIndex? Index, ProfileTemplate? Template, StudentFormData? Student, IReadOnlyList<ChoiceCategoryView>? Categories);

    private async Task<Source> LoadAsync(CancellationToken cancellationToken)
    {
        if (_currentUser.StudentId is not { } studentId) return new Source("We could not find your record.", ErrorCodes.NotFound, null, null, null, null);
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        var template = index.ResolveProfile(ProfileAudience.Student, await _reference.FindCurrentTermIdAsync(cancellationToken));
        if (template is null) return new Source("The profile questions are not published yet.", ErrorCodes.ProfileFormNotPublished, null, null, null, null);
        var student = await _profiles.GetStudentFormDataAsync(studentId, cancellationToken);
        if (student is null) return new Source("We could not find your record.", ErrorCodes.NotFound, null, null, null, null);
        return new Source(null, null, index, template, student, await _reference.GetChoiceCategoriesAsync(cancellationToken));
    }

    private (ProfileFormModel Model, ClaimFormEvaluationDto Evaluation) Evaluate(Source source, ClaimFormValuesRequest request)
    {
        var overlay = new ProfileFormOverlay(
            (request.Values ?? new Dictionary<string, JsonElement>()).ToDictionary(v => v.Key, v => ProfileValues.FromJson(v.Value), StringComparer.Ordinal),
            new Dictionary<string, IReadOnlyList<ProfileFormEntryValues>>());
        var today = _clock.EasternToday;
        var model = ProfileFormBuilder.Compose(
            source.Index!, source.Template!, source.Student, source.Categories!, ProfileFormBuilder.Language(request.Lang), today, StudentOptions, overlay);
        var check = ProfileFormChecker.Check(model, today);

        var hiddenSections = new List<string>();
        var hiddenQuestions = new List<string>();
        var required = new List<string>();
        foreach (var section in model.Sections.SelectMany(ClaimCollegeFormService.Flatten))
        {
            if (!ProfileRuleEvaluator.IsVisible(section.Rules, model.Facts))
            {
                hiddenSections.Add(section.Section.SectionKey);
                continue;
            }

            foreach (var question in section.Questions)
            {
                if (!ProfileRuleEvaluator.IsVisible(question.Rules, model.Facts)) hiddenQuestions.Add(question.ValueKey);
                else if (ProfileRuleEvaluator.IsRequired(question.Rules, question.Placement.IsRequired, model.Facts)) required.Add(question.ValueKey);
            }
        }

        return (model, new ClaimFormEvaluationDto(check.Errors, check.Calculated, hiddenSections, hiddenQuestions, required));
    }
}
