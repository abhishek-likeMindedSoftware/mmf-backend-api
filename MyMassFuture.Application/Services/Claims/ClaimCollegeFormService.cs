using System.Globalization;
using System.Text.Json;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Profiles;
using MyMassFuture.Application.Services.Profiles;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Claims;

/// <inheritdoc cref="IClaimCollegeFormService"/>
public sealed class ClaimCollegeFormService : IClaimCollegeFormService
{
    /// <summary>Where the college step sits in the wizard: right after "Contact and communication".</summary>
    private const int CollegeStepPosition = 5;

    // The student's own form: nothing hidden from them and nothing kept back as "DHE only".
    private static readonly ProfileFormOptions StudentOptions = new(HideDheOnly: false, IncludeHidden: false);

    private readonly IClaimRepository _claims;
    private readonly IProfileRepository _profiles;
    private readonly IReferenceRepository _reference;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public ClaimCollegeFormService(
        IClaimRepository claims, IProfileRepository profiles, IReferenceRepository reference, IUnitOfWork unitOfWork, ICurrentUser currentUser, IClock clock)
    {
        _claims = claims;
        _profiles = profiles;
        _reference = reference;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<bool> HasQuestionsAsync(Claim claim, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(claim);
        if (claim.ClaimFormTemplateId is null) return false;
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        if (index.Template(claim.ClaimFormTemplateId.Value) is not { } template) return false;

        var model = ProfileFormBuilder.Compose(
            index, template, null, await _reference.GetChoiceCategoriesAsync(cancellationToken), ProfileFormBuilder.English, _clock.EasternToday, StudentOptions, overlay: null);
        return model.Sections.SelectMany(Flatten).Any(s => s.Questions.Any(IsInput));
    }

    public async Task<ServiceResult<ProfileFormDto>> GetAsync(string claimNumber, string? lang, CancellationToken cancellationToken)
    {
        var source = await LoadAsync(claimNumber, cancellationToken);
        if (source.Failure is not null) return ServiceResult<ProfileFormDto>.NotFound(source.Failure);

        var form = ProfileFormBuilder.Build(
            source.Index!, source.Template!, source.Student, source.Categories!, lang, _clock.EasternToday, StudentOptions);
        return ServiceResult<ProfileFormDto>.Ok(form with { ReadOnly = source.Claim!.Status != ClaimStatus.Draft });
    }

    public async Task<ServiceResult<ClaimFormEvaluationDto>> EvaluateAsync(string claimNumber, ClaimFormValuesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var source = await LoadAsync(claimNumber, cancellationToken);
        if (source.Failure is not null) return ServiceResult<ClaimFormEvaluationDto>.NotFound(source.Failure);

        var (_, evaluation) = Evaluate(source, request);
        return ServiceResult<ClaimFormEvaluationDto>.Ok(evaluation);
    }

    public async Task<ServiceResult<ClaimFormEvaluationDto>> SaveAsync(string claimNumber, ClaimFormValuesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_currentUser.IsPreview) return ServiceResult<ClaimFormEvaluationDto>.Forbidden("Preview is read only.", ErrorCodes.PreviewReadOnly);
        var source = await LoadAsync(claimNumber, cancellationToken);
        if (source.Failure is not null) return ServiceResult<ClaimFormEvaluationDto>.NotFound(source.Failure);
        var claim = source.Claim!;
        if (claim.Status != ClaimStatus.Draft)
        {
            return ServiceResult<ClaimFormEvaluationDto>.Invalid(ErrorCodes.ClaimNotDraft, "This claim was already submitted, so it cannot be changed.");
        }

        var (model, evaluation) = Evaluate(source, request);
        if (evaluation.Errors.Count > 0)
        {
            var errors = evaluation.Errors.ToDictionary(e => e.QuestionKey, e => e.Codes.ToArray(), StringComparer.Ordinal);
            return ServiceResult<ClaimFormEvaluationDto>.ValidationFailed(errors, "Check the answers marked below.");
        }

        var now = _clock.UtcNow;
        var stored = await _claims.GetAnswersAsync(claim.Id, cancellationToken);
        var questions = model.Sections.SelectMany(Flatten).Where(s => !s.Section.IsRepeatable).SelectMany(s => s.Questions.Select(q => (Section: s, Question: q))).ToList();
        foreach (var (section, question) in questions.Where(q => IsInput(q.Question)))
        {
            var shown = ProfileRuleEvaluator.IsVisible(section.Rules, model.Facts) && ProfileRuleEvaluator.IsVisible(question.Rules, model.Facts);
            var existing = stored.FirstOrDefault(a => a.QuestionId == question.Source.Id);
            var value = shown ? ProfileValues.Normalize(question.Value) : null;

            // A hidden or cleared question keeps no answer.
            if (value is null or "")
            {
                if (existing is not null) _claims.RemoveAnswer(existing);
                continue;
            }

            if (existing is null)
            {
                existing = new ProfileAnswer { QuestionId = question.Source.Id, StudentId = claim.StudentId, ClaimId = claim.Id };
                _claims.AddAnswer(existing);
            }

            Write(existing, question.FieldType, value, now);
        }

        var submission = await _claims.FindSubmissionAsync(claim.Id, cancellationToken);
        if (submission is null)
        {
            submission = new ProfileSubmission { TemplateId = source.Template!.Id, StudentId = claim.StudentId, ClaimId = claim.Id };
            _claims.AddSubmission(submission);
        }

        submission.TemplateVersion = source.Template!.Version;
        submission.Status = ProfileSubmissionStatus.Completed;
        submission.CompletionPercent = 100;
        submission.CompletedAt = now;

        claim.ConfirmedClaimQuestionsAt = now;
        claim.LastSavedAt = now;
        if (claim.CurrentStep <= CollegeStepPosition) claim.CurrentStep = CollegeStepPosition + 1;
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<ClaimFormEvaluationDto>.Ok(evaluation);
    }

    // ---------- building and checking the form ----------

    private sealed record Source(
        string? Failure, Claim? Claim, ProfileCatalogIndex? Index, ProfileTemplate? Template, StudentFormData? Student, IReadOnlyList<ChoiceCategoryView>? Categories);

    private async Task<Source> LoadAsync(string claimNumber, CancellationToken cancellationToken)
    {
        const string NotFound = "We could not find that claim.";
        if (_currentUser.StudentId is not { } studentId) return new Source(NotFound, null, null, null, null, null);
        var claim = await _claims.FindAsync(studentId, claimNumber, cancellationToken);
        if (claim?.ClaimFormTemplateId is not { } templateId) return new Source(NotFound, null, null, null, null, null);

        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        if (index.Template(templateId) is not { } template) return new Source(NotFound, null, null, null, null, null);

        // The student's profile facts (name, grade, ...) plus this claim's answers: a claim answer never reads or writes the profile.
        var profile = await _profiles.GetStudentFormDataAsync(studentId, cancellationToken);
        if (profile is null) return new Source(NotFound, null, null, null, null, null);
        var student = new StudentFormData
        {
            Student = profile.Student, HighSchoolName = profile.HighSchoolName, Entries = [],
            Answers = await _claims.GetAnswersAsync(claim.Id, cancellationToken),
        };
        return new Source(null, claim, index, template, student, await _reference.GetChoiceCategoriesAsync(cancellationToken));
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
        foreach (var section in model.Sections.SelectMany(Flatten))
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

    internal static IEnumerable<ProfileFormSection> Flatten(ProfileFormSection section) => section.SubSections.Prepend(section);

    /// <summary>A question the student answers (not a text block, a calculation or a shown value).</summary>
    internal static bool IsInput(ProfileFormQuestion question) =>
        question.FieldType is not (ProfileFieldType.Content or ProfileFieldType.Display or ProfileFieldType.Calculation or ProfileFieldType.Hidden);

    /// <summary>Puts the answer in the one column its field type uses, the same columns the form reads back.</summary>
    internal static void Write(ProfileAnswer answer, ProfileFieldType type, object value, DateTime now)
    {
        answer.ValueText = null;
        answer.ValueNumber = null;
        answer.ValueDate = null;
        answer.ValueBool = null;
        answer.ValueJson = null;
        answer.AnsweredAt = now;
        switch (type)
        {
            case ProfileFieldType.Number or ProfileFieldType.Decimal or ProfileFieldType.Currency or ProfileFieldType.Year:
                answer.ValueNumber = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
                break;
            case ProfileFieldType.Date:
                answer.ValueDate = ProfileValues.TryParseDate(value as string, out var date) ? date : null;
                break;
            case ProfileFieldType.YesNo or ProfileFieldType.Toggle or ProfileFieldType.Acknowledgement:
                answer.ValueBool = value as bool?;
                break;
            case ProfileFieldType.MultiChoice or ProfileFieldType.Ranking or ProfileFieldType.Address or ProfileFieldType.Matrix:
                answer.ValueJson = JsonSerializer.Serialize(value);
                break;
            default:
                answer.ValueText = value as string ?? Convert.ToString(value, CultureInfo.InvariantCulture);
                break;
        }
    }
}
