using System.Globalization;
using System.Text.Json;
using MyMassFuture.Application.Models.Profiles;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Profiles;

/// <summary>Who the form is built for.</summary>
/// <param name="HideDheOnly">Leave out questions not delivered to colleges (institution users).</param>
/// <param name="IncludeHidden">Include Hidden questions: true only for DHE staff forms (console preview, Student 360), never the portal.</param>
/// <param name="GuardianFullName">The guardian's name for a guardian's form (the <c>guardian.fullName</c> fact); null otherwise.</param>
internal sealed record ProfileFormOptions(bool HideDheOnly, bool IncludeHidden, string? GuardianFullName = null);

/// <summary>Values to use instead of the stored ones (the console preview's edits): values by valueKey, entries by section key.</summary>
internal sealed record ProfileFormOverlay(
    IReadOnlyDictionary<string, object?> Values,
    IReadOnlyDictionary<string, IReadOnlyList<ProfileFormEntryValues>> Entries);

internal sealed record ProfileFormEntryValues(string Id, IReadOnlyDictionary<string, object?> Values);

/// <summary>A built form before it becomes a DTO: what the DTO, completeness and the preview check all read.</summary>
internal sealed class ProfileFormModel
{
    public required ProfileTemplate Template { get; init; }

    /// <summary>Every fact, answers (<c>answer:&lt;valueKey&gt;</c>) and top-level Calculation results included.</summary>
    public required IReadOnlyDictionary<string, object?> Facts { get; init; }

    public required IReadOnlyList<ProfileFormSection> Sections { get; init; }

    /// <summary>Top-level Calculation results by question key.</summary>
    public required IReadOnlyDictionary<string, object?> Calculated { get; init; }

    /// <summary>The name a Signature matches when its config does not say: the template audience's.</summary>
    public string DefaultSignatureFact =>
        Template.Audience == ProfileAudience.Guardian ? ProfileFacts.GuardianFullName : ProfileFacts.StudentFullName;
}

internal sealed class ProfileFormSection
{
    public required ProfileSection Section { get; init; }
    public required SectionTranslationDto? Translation { get; init; }
    public required ProfileRuleSet? Rules { get; init; }
    public required IReadOnlyList<ProfileFormQuestion> Questions { get; init; }

    /// <summary>For a repeatable section only.</summary>
    public List<ProfileFormEntry>? Entries { get; set; }

    public List<ProfileFormSection> SubSections { get; } = [];
}

internal sealed class ProfileFormQuestion
{
    public required ProfileSectionQuestion Placement { get; init; }
    public required ProfileQuestion Question { get; init; }

    /// <summary>The question whose type, config, choices and answer are used: a Reference's target, otherwise the question.</summary>
    public required ProfileQuestion Source { get; init; }

    public required ProfileQuestionConfig Config { get; init; }
    public required IReadOnlyList<ChoiceView>? Choices { get; init; }
    public required ProfileRuleSet? Rules { get; init; }

    public string ValueKey => Source.QuestionKey;
    public ProfileFieldType FieldType => Source.FieldType;

    /// <summary>The top-level value (null for questions of a repeatable section: their values are in the entries).</summary>
    public object? Value { get; set; }

    public DateTime? AnsweredAt { get; set; }
}

/// <summary>One repeatable entry: its values by valueKey (Calculations and Displays included) and its facts (entry first).</summary>
internal sealed record ProfileFormEntry(string Id, Guid? StoredId, Dictionary<string, object?> Values, IReadOnlyDictionary<string, object?> Facts);

/// <summary>
/// Builds the read-only <see cref="ProfileFormDto"/> for a template version (portal plan 8.2 and profile-question-types.md
/// section 6): the console preview now, Student 360 and the portal later. With a student, bound questions read the
/// record's columns under their FieldPolicy and other questions read the student's answers. A Reference shows its
/// target, a Display a fact or answer, a Calculation its result (<see cref="ProfileCalculator"/>, in dependency order and
/// before rules run); completeness uses <see cref="ProfileRuleEvaluator"/>.
/// </summary>
internal static class ProfileFormBuilder
{
    public const string English = "en";
    private const string SasidMask = "••••••";
    private const int SasidVisibleDigits = 4;
    private const int AdultAge = 18;
    private const string ListSeparator = ", ";
    private static readonly CultureInfo UsCulture = CultureInfo.GetCultureInfo("en-US");

    public static ProfileFormDto Build(
        ProfileCatalogIndex index,
        ProfileTemplate template,
        StudentFormData? student,
        IReadOnlyList<ChoiceCategoryView> categories,
        string? language,
        DateOnly easternToday,
        ProfileFormOptions options)
    {
        var lang = Language(language);
        var model = Compose(index, template, student, categories, lang, easternToday, options, overlay: null);
        var sections = model.Sections.Select(s => SectionDto(s, lang)).ToList();
        var (percent, missing) = Completeness(sections, model.Facts);
        return new ProfileFormDto
        {
            TemplateCode = template.Code,
            TemplateVersion = template.Version,
            Title = template.Name,
            ReadOnly = true,
            Facts = model.Facts.Where(f => !f.Key.StartsWith(ProfileValues.AnswerFactPrefix, StringComparison.Ordinal))
                .ToDictionary(f => f.Key, f => f.Value, StringComparer.Ordinal),
            CompletenessPercent = percent,
            MissingRequired = missing,
            Sections = sections,
        };
    }

    public static string Language(string? language) => string.IsNullOrWhiteSpace(language) ? English : language.Trim().ToLowerInvariant();

    /// <summary>Reads every value (stored, or from <paramref name="overlay"/>), then computes Calculations and Displays.</summary>
    public static ProfileFormModel Compose(
        ProfileCatalogIndex index,
        ProfileTemplate template,
        StudentFormData? student,
        IReadOnlyList<ChoiceCategoryView> categories,
        string lang,
        DateOnly easternToday,
        ProfileFormOptions options,
        ProfileFormOverlay? overlay)
    {
        var choices = categories.ToDictionary(c => c.Code, c => c.Choices, StringComparer.Ordinal);
        var answers = student?.Answers ?? [];
        var facts = BaseFacts(student, easternToday, options);
        var byKey = index.Catalog.Questions.GroupBy(q => q.QuestionKey, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        ProfileAnswer? Answer(ProfileQuestion question, Guid? entryId) =>
            answers.FirstOrDefault(a => a.QuestionId == question.Id && a.SectionEntryId == entryId);

        object? Stored(ProfileFormQuestion q, Guid? entryId)
        {
            if (q.Source.BoundFieldPolicy is { } policy)
            {
                return entryId is null && student is not null ? BoundValue(policy, student) : null;
            }

            var value = ValueOf(Answer(q.Source, entryId), q.FieldType);
            return value is null && q.FieldType == ProfileFieldType.Hidden ? q.Config.DefaultValue : value;
        }

        ProfileFormQuestion? Placed(ProfileSectionQuestion placement)
        {
            if (index.Question(placement.QuestionId) is not { IsActive: true } question
                || (options.HideDheOnly && !question.IncludeInDelivery)
                || (!options.IncludeHidden && question.FieldType == ProfileFieldType.Hidden))
            {
                return null;
            }

            var source = question;
            if (question.FieldType == ProfileFieldType.Reference)
            {
                // A Reference with no usable target is left out; publish reports it.
                var key = ProfileJson.Config(question.ConfigJson).ReferenceKey;
                if (key is null || byKey.GetValueOrDefault(key) is not { IsActive: true } target
                    || ProfileQuestionConfigRules.WithoutAnswer.Contains(target.FieldType)
                    || (options.HideDheOnly && !target.IncludeInDelivery))
                {
                    return null;
                }

                source = target;
            }

            var config = ProfileJson.Config(source.ConfigJson);
            return new ProfileFormQuestion
            {
                Placement = placement,
                Question = question,
                Source = source,
                Config = config,
                Choices = ChoicesOf(source, config, choices),
                Rules = ProfileJson.Rules(placement.RulesJson),
            };
        }

        ProfileFormSection SectionOf(ProfileSection section) => new()
        {
            Section = section,
            Translation = ProfileJson.Translations<SectionTranslationDto>(section.TranslationsJson).GetValueOrDefault(lang),
            Rules = ProfileJson.Rules(section.RulesJson),
            Questions = ProfileCatalogIndex.ActivePlacements(section).Select(Placed).OfType<ProfileFormQuestion>().ToList(),
        };

        var sections = new List<ProfileFormSection>();
        foreach (var top in ProfileCatalogIndex.TopSectionIds(template).Select(index.Section).OfType<ProfileSection>().Where(s => s.IsActive))
        {
            var formSection = SectionOf(top);
            formSection.SubSections.AddRange(index.SubSectionsOf(top.Id).Where(s => s.IsActive).Select(SectionOf));
            sections.Add(formSection);
        }

        var all = sections.SelectMany(s => s.SubSections.Prepend(s)).ToList();
        var single = all.Where(s => !s.Section.IsRepeatable).SelectMany(s => s.Questions).ToList();

        // Answers first (Calculations may read any question), then Calculations, then Displays.
        foreach (var q in single.Where(q => HoldsAnswer(q.FieldType)))
        {
            q.Value = overlay is not null && overlay.Values.TryGetValue(q.ValueKey, out var posted) ? posted : Stored(q, null);
            q.AnsweredAt = q.Source.BoundFieldPolicy is null ? Answer(q.Source, null)?.AnsweredAt : null;
            facts[ProfileValues.AnswerFact(q.ValueKey)] = q.Value;
        }

        var calculated = new Dictionary<string, object?>(StringComparer.Ordinal);
        Calculate(single, facts, easternToday, calculated);
        foreach (var q in single)
        {
            q.Value = q.FieldType switch
            {
                ProfileFieldType.Calculation => calculated.GetValueOrDefault(q.ValueKey),
                ProfileFieldType.Display => q.Config.Source is { } source ? facts.GetValueOrDefault(source) : null,
                _ => q.Value,
            };
        }

        foreach (var section in all.Where(s => s.Section.IsRepeatable))
        {
            var stored = (student?.Entries ?? [])
                .Where(e => e.SectionId == section.Section.Id)
                .OrderBy(e => e.SortOrder)
                .Select(e => (Id: e.Id.ToString(), StoredId: (Guid?)e.Id, Values: EntryValues(section, q => Stored(q, e.Id))));
            var source = overlay is not null && overlay.Entries.TryGetValue(section.Section.SectionKey, out var posted)
                ? posted.Select(e => (e.Id, StoredId: Guid.TryParse(e.Id, out var id) ? id : (Guid?)null, Values: EntryValues(section, q => e.Values.GetValueOrDefault(q.ValueKey))))
                : stored;
            section.Entries = source.Select(e => Entry(section, e.Id, e.StoredId, e.Values, facts, easternToday)).ToList();
        }

        return new ProfileFormModel { Template = template, Facts = facts, Sections = sections, Calculated = calculated };
    }

    /// <summary>An entry's answers by valueKey (a Reference and its target in one section share the value).</summary>
    private static Dictionary<string, object?> EntryValues(ProfileFormSection section, Func<ProfileFormQuestion, object?> read)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var q in section.Questions.Where(q => HoldsAnswer(q.FieldType)))
        {
            values.TryAdd(q.ValueKey, read(q));
        }

        return values;
    }

    /// <summary>The entry's facts are the form's with the entry's answers on top; its Calculations and Displays read them.</summary>
    private static ProfileFormEntry Entry(
        ProfileFormSection section, string id, Guid? storedId, Dictionary<string, object?> values, IReadOnlyDictionary<string, object?> formFacts, DateOnly today)
    {
        var facts = new Dictionary<string, object?>(formFacts, StringComparer.Ordinal);
        foreach (var (key, value) in values)
        {
            facts[ProfileValues.AnswerFact(key)] = value;
        }

        var results = new Dictionary<string, object?>(StringComparer.Ordinal);
        Calculate(section.Questions, facts, today, results);
        foreach (var (key, value) in results)
        {
            values[key] = value;
        }

        foreach (var q in section.Questions.Where(q => q.FieldType == ProfileFieldType.Display))
        {
            values[q.ValueKey] = q.Config.Source is { } source ? facts.GetValueOrDefault(source) : null;
        }

        return new ProfileFormEntry(id, storedId, values, facts);
    }

    /// <summary>
    /// Computes the Calculations among <paramref name="questions"/> in dependency order, writing each result to the facts
    /// as <c>answer:&lt;key&gt;</c>. Saves reject cycles; one found anyway (an older bank) leaves the later result null.
    /// </summary>
    private static void Calculate(
        IEnumerable<ProfileFormQuestion> questions, Dictionary<string, object?> facts, DateOnly today, Dictionary<string, object?> results)
    {
        var calculations = questions.Where(q => q.FieldType == ProfileFieldType.Calculation)
            .GroupBy(q => q.ValueKey, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Config, StringComparer.Ordinal);
        var started = new HashSet<string>(StringComparer.Ordinal);

        void Compute(string key)
        {
            if (!started.Add(key))
            {
                return;
            }

            var config = calculations[key];
            if (ProfileCalculator.Parse(config.Expression).Node is { } node)
            {
                foreach (var name in ProfileCalculator.References(node).Where(calculations.ContainsKey))
                {
                    Compute(name);
                }
            }

            var result = ProfileCalculator.Calculate(config, facts, today);
            facts[ProfileValues.AnswerFact(key)] = result;
            results[key] = result;
        }

        foreach (var key in calculations.Keys)
        {
            Compute(key);
        }
    }

    private static Dictionary<string, object?> BaseFacts(StudentFormData? student, DateOnly today, ProfileFormOptions options)
    {
        var s = student?.Student;
        var facts = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [ProfileFacts.StudentIsUnder18] = s is null ? null : AgeOn(s.DateOfBirth, today) < AdultAge,
            [ProfileFacts.StudentGraduationYear] = s?.GraduationYear,
            [ProfileFacts.StudentState] = s?.State,
            [ProfileFacts.StudentFirstName] = s?.FirstName,
            [ProfileFacts.StudentLastName] = s?.LastName,
            [ProfileFacts.StudentFullName] = s is null ? null : $"{s.FirstName} {s.LastName}",
            [ProfileFacts.StudentDateOfBirth] = s is null ? null : ProfileValues.FormatDate(s.DateOfBirth),
            [ProfileFacts.StudentHighSchool] = student?.HighSchoolName,
        };
        if (options.GuardianFullName is not null)
        {
            facts[ProfileFacts.GuardianFullName] = options.GuardianFullName;
        }

        return facts;
    }

    /// <summary>The category's active choices, filtered by <c>allowedChoices</c> when set (category order kept).</summary>
    private static IReadOnlyList<ChoiceView>? ChoicesOf(ProfileQuestion source, ProfileQuestionConfig config, IReadOnlyDictionary<string, IReadOnlyList<ChoiceView>> choices)
    {
        if (!ProfileTemplateProblems.IsChoice(source.FieldType) || source.ChoiceCategory is null)
        {
            return null;
        }

        var all = choices.GetValueOrDefault(source.ChoiceCategory) ?? [];
        return config.AllowedChoices is { Count: > 0 } allowed ? all.Where(c => allowed.Contains(c.Code)).ToList() : all;
    }

    /// <summary>Types with an answer of their own to read: not Content, Display or Calculation.</summary>
    private static bool HoldsAnswer(ProfileFieldType type) =>
        type is not (ProfileFieldType.Content or ProfileFieldType.Display or ProfileFieldType.Calculation);

    private static ProfileSectionDto SectionDto(ProfileFormSection section, string lang)
    {
        var s = section.Section;
        return new ProfileSectionDto
        {
            Key = s.SectionKey,
            Title = section.Translation?.Title ?? s.Title,
            Description = section.Translation?.Description ?? s.Description,
            Rules = section.Rules,
            IsRepeatable = s.IsRepeatable,
            MinEntries = s.MinEntries,
            MaxEntries = s.MaxEntries,
            Questions = section.Questions.Select(q => QuestionDto(q, lang)).ToList(),
            Entries = section.Entries?.Select(e => new ProfileEntryDto(e.StoredId ?? Guid.Empty, e.Values)).ToList(),
            SubSections = section.SubSections.Select(sub => SectionDto(sub, lang)).ToList(),
        };
    }

    private static ProfileQuestionDto QuestionDto(ProfileFormQuestion q, string lang)
    {
        var own = ProfileJson.Translations<QuestionTranslationDto>(q.Question.TranslationsJson).GetValueOrDefault(lang);
        var isReference = q.Source != q.Question;
        var target = isReference ? ProfileJson.Translations<QuestionTranslationDto>(q.Source.TranslationsJson).GetValueOrDefault(lang) : null;
        var policy = q.Source.BoundFieldPolicy;
        var options = q.Choices?.Select(c => new ProfileChoiceDto(c.Code, c.Label)).ToList();
        return new ProfileQuestionDto
        {
            Key = q.Question.QuestionKey,
            Label = own?.Label ?? q.Question.Label,
            HelpText = own?.HelpText ?? q.Question.HelpText ?? policy?.HelpText ?? (isReference ? target?.HelpText ?? q.Source.HelpText : null),
            Placeholder = own?.Placeholder ?? q.Question.Placeholder ?? (isReference ? target?.Placeholder ?? q.Source.Placeholder : null),
            FieldType = q.FieldType,
            Choices = options,
            Config = q.Config,
            ValueKey = q.ValueKey,
            ReferenceKey = isReference ? q.Source.QuestionKey : null,
            AnsweredAt = q.AnsweredAt,
            IsRequired = q.Placement.IsRequired,
            Rules = q.Rules,
            BoundField = ProfileCatalogIndex.BoundField(q.Source),
            SourceLabel = policy?.SourceLabel,
            Editable = policy?.StudentEditable ?? true,
            RequiresReview = policy?.RequiresDheReview ?? false,
            Value = q.Value,
            DisplayValue = DisplayText(q, q.Value, options),
        };
    }

    /// <summary>Visible required questions answered, rounded down; a visible required repeating section needs MinEntries (default 1).</summary>
    private static (int Percent, IReadOnlyList<MissingRequiredDto> Missing) Completeness(
        IReadOnlyList<ProfileSectionDto> sections, IReadOnlyDictionary<string, object?> facts)
    {
        var total = 0;
        var answered = 0;
        var missing = new List<MissingRequiredDto>();

        void Visit(ProfileSectionDto section)
        {
            if (!ProfileRuleEvaluator.IsVisible(section.Rules, facts))
            {
                return;
            }

            var counted = section.Questions.Where(q => ProfileTemplateProblems.IsAnswerable(q.FieldType)).ToList();
            if (section.IsRepeatable)
            {
                var required = counted.FirstOrDefault(q => ProfileRuleEvaluator.IsRequired(q.Rules, q.IsRequired, facts));
                if (required is not null)
                {
                    total++;
                    if ((section.Entries?.Count ?? 0) >= (section.MinEntries ?? 1))
                    {
                        answered++;
                    }
                    else
                    {
                        missing.Add(new MissingRequiredDto(section.Key, required.Key, section.Title));
                    }
                }
            }
            else
            {
                foreach (var question in counted.Where(q => ProfileRuleEvaluator.IsRequired(q.Rules, q.IsRequired, facts)))
                {
                    total++;
                    if (ProfileRuleEvaluator.IsFilled(question.Value))
                    {
                        answered++;
                    }
                    else
                    {
                        missing.Add(new MissingRequiredDto(section.Key, question.Key, question.Label));
                    }
                }
            }

            foreach (var sub in section.SubSections)
            {
                Visit(sub);
            }
        }

        foreach (var section in sections)
        {
            Visit(section);
        }

        return (total == 0 ? 100 : answered * 100 / total, missing);
    }

    private static int AgeOn(DateOnly birthDate, DateOnly today)
    {
        var age = today.Year - birthDate.Year;
        return birthDate > today.AddYears(-age) ? age - 1 : age;
    }

    /// <summary>The value of a bound question from the record's column. Unknown columns read as empty.</summary>
    private static object? BoundValue(FieldPolicy policy, StudentFormData data)
    {
        if (policy.EntityName != nameof(Student))
        {
            return null;
        }

        var s = data.Student;
        return policy.FieldName switch
        {
            nameof(Student.Sasid) => s.Sasid.Length > SasidVisibleDigits ? SasidMask + s.Sasid[^SasidVisibleDigits..] : s.Sasid,
            nameof(Student.FirstName) => s.FirstName,
            nameof(Student.MiddleName) => s.MiddleName,
            nameof(Student.LastName) => s.LastName,
            nameof(Student.Suffix) => s.Suffix,
            nameof(Student.PreferredName) => s.PreferredName,
            nameof(Student.DateOfBirth) => ProfileValues.FormatDate(s.DateOfBirth),
            nameof(Student.HighSchool) => data.HighSchoolName,
            nameof(Student.GraduationYear) => s.GraduationYear,
            nameof(Student.AddressLine1) => s.AddressLine1,
            nameof(Student.AddressLine2) => s.AddressLine2,
            nameof(Student.City) => s.City,
            nameof(Student.State) => s.State,
            nameof(Student.PostalCode) => s.PostalCode,
            nameof(Student.Email) => s.Email,
            nameof(Student.MobilePhone) => s.MobilePhone,
            nameof(Student.SmsOptIn) => s.SmsOptIn,
            nameof(Student.PreferredLanguage) => s.PreferredLanguage,
            _ => null,
        };
    }

    /// <summary>A stored answer as the form shows it, by the column its type uses (02-data-model.md, ProfileAnswer).</summary>
    private static object? ValueOf(ProfileAnswer? answer, ProfileFieldType type)
    {
        if (answer is null)
        {
            return null;
        }

        return type switch
        {
            ProfileFieldType.Number or ProfileFieldType.Decimal or ProfileFieldType.Currency or ProfileFieldType.Year => answer.ValueNumber,
            ProfileFieldType.Date => answer.ValueDate is { } date ? ProfileValues.FormatDate(date) : null,
            ProfileFieldType.YesNo or ProfileFieldType.Toggle or ProfileFieldType.Acknowledgement => answer.ValueBool,
            ProfileFieldType.MultiChoice or ProfileFieldType.Ranking => Json<string[]>(answer.ValueJson),
            ProfileFieldType.Address => Json<Dictionary<string, string?>>(answer.ValueJson),
            ProfileFieldType.Matrix => Json<Dictionary<string, string[]>>(answer.ValueJson),
            ProfileFieldType.File => answer.DocumentId?.ToString(),
            ProfileFieldType.Content or ProfileFieldType.Display or ProfileFieldType.Calculation => null,
            _ => answer.ValueText,
        };
    }

    private static T? Json<T>(string? json) where T : class => json is null ? null : JsonSerializer.Deserialize<T>(json);

    /// <summary>The value as text for read-only display: choice labels, dollars, Yes or No, an address line, matrix rows.</summary>
    private static string? DisplayText(ProfileFormQuestion q, object? raw, IReadOnlyList<ProfileChoiceDto>? options)
    {
        string Label(string code) => options?.FirstOrDefault(o => o.Code == code)?.Label ?? code;
        var currency = q.FieldType == ProfileFieldType.Currency
            || (q.FieldType == ProfileFieldType.Calculation && q.Config.ResultType == ProfileCalculator.ResultCurrency);
        return ProfileValues.Normalize(raw) switch
        {
            null => null,
            bool flag => flag ? "Yes" : "No",
            double number when currency => number.ToString("C0", UsCulture),
            double number => ProfileCalculator.FormatNumber(number),
            string text when q.FieldType == ProfileFieldType.SingleChoice => Label(text),
            string text => text,
            IReadOnlyList<object?> items => string.Join(ListSeparator, items.Select(i => Label(ProfileCalculator.Text(i)))),
            IReadOnlyDictionary<string, object?> map when q.FieldType == ProfileFieldType.Matrix => MatrixText(q.Config, map),
            IReadOnlyDictionary<string, object?> map => AddressText(map),
            _ => null,
        };
    }

    private static string? AddressText(IReadOnlyDictionary<string, object?> address)
    {
        string? Part(string name) => (address.GetValueOrDefault(name) as string)?.Trim() is { Length: > 0 } part ? part : null;
        var stateZip = string.Join(' ', new[] { Part(ProfileConfigLimits.AddressState), Part(ProfileConfigLimits.AddressPostalCode) }.OfType<string>());
        var parts = new[] { Part(ProfileConfigLimits.AddressLine1), Part(ProfileConfigLimits.AddressLine2), Part(ProfileConfigLimits.AddressCity), stateZip }
            .Where(p => !string.IsNullOrEmpty(p));
        var text = string.Join(ListSeparator, parts);
        return text.Length == 0 ? null : text;
    }

    private static string? MatrixText(ProfileQuestionConfig config, IReadOnlyDictionary<string, object?> matrix)
    {
        string Label(IReadOnlyList<ProfileMatrixOption>? options, string code) => options?.FirstOrDefault(o => o.Code == code)?.Label ?? code;
        var rows = matrix
            .Where(row => row.Value is IReadOnlyList<object?> { Count: > 0 })
            .Select(row => $"{Label(config.Rows, row.Key)}: {string.Join(ListSeparator, ((IReadOnlyList<object?>)row.Value!).Select(c => Label(config.Columns, ProfileCalculator.Text(c))))}")
            .ToList();
        return rows.Count == 0 ? null : string.Join("; ", rows);
    }
}
