using System.Text.RegularExpressions;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Profiles;

/// <summary>The limits, defaults and allowed values of ConfigJson (profile-question-types.md section 2).</summary>
internal static class ProfileConfigLimits
{
    public const int ShortTextMaxDefault = 200;
    public const int ShortTextMaxLimit = 500;
    public const int LongTextMax = 4000;
    public const int PatternMaxLength = 200;
    public const int PatternMessageMaxLength = 200;
    public const int YearMin = 1900;
    public const int YearMax = 2100;
    public const int DecimalsDefault = 2;
    public const int DecimalsMax = 4;
    public const decimal CurrencyMinDefault = 0;
    public const int EmailMax = 254;
    public const int SelectionsMax = 50;
    public const int MaxItemsLimit = 50;
    public const int MaxSizeMbLimit = 25;
    public const int MatrixRowsMax = 20;
    public const int MatrixColumnsMax = 10;
    public const int MatrixLabelMax = 100;
    public const int StatementMax = 2000;
    public const int SignatureMax = 200;
    public const int HiddenMax = 500;
    public const int AddressLineMax = 100;
    public const int CityMax = 60;

    public const string PhoneUs = "US";
    public const string PhoneAny = "any";
    public const string Zip5 = "zip5";
    public const string Zip5Or9 = "zip5or9";
    public const string DateAny = "any";
    public const string DatePast = "past";
    public const string DatePastOrToday = "pastOrToday";
    public const string DateFuture = "future";
    public const string DateTodayOrFuture = "todayOrFuture";

    public const string AddressLine1 = "line1";
    public const string AddressLine2 = "line2";
    public const string AddressCity = "city";
    public const string AddressState = "state";
    public const string AddressPostalCode = "postalCode";

    public static readonly IReadOnlyList<string> AddressParts = [AddressLine1, AddressLine2, AddressCity, AddressState, AddressPostalCode];

    public static readonly IReadOnlySet<string> PhoneCountries = new HashSet<string>(StringComparer.Ordinal) { PhoneUs, PhoneAny };
    public static readonly IReadOnlySet<string> ZipFormats = new HashSet<string>(StringComparer.Ordinal) { Zip5, Zip5Or9 };
    public static readonly IReadOnlySet<string> ChoiceDisplays = new HashSet<string>(StringComparer.Ordinal) { "auto", "radio", "dropdown" };

    public static readonly IReadOnlySet<string> DateRules = new HashSet<string>(StringComparer.Ordinal)
    {
        DateAny, DatePast, DatePastOrToday, DateFuture, DateTodayOrFuture,
    };

    /// <summary>A Matrix cell as <c>lockedCells</c> writes it: <c>row:column</c>.</summary>
    public static string MatrixCell(string row, string column) => $"{row}:{column}";
}

/// <summary>What a question save checks its config against, besides the config itself.</summary>
/// <param name="QuestionKey">The key being saved.</param>
/// <param name="EditingId">The question being changed; null for a new one.</param>
/// <param name="ChoiceCodes">The active codes of the question's choice category (choice types).</param>
/// <param name="AllowedUploadTypes">The <c>AllowedUploadTypes</c> setting, for File questions.</param>
/// <param name="Bank">Every question in the bank.</param>
internal sealed record ProfileConfigContext(
    string QuestionKey,
    Guid? EditingId,
    IReadOnlyCollection<string> ChoiceCodes,
    IReadOnlyCollection<string> AllowedUploadTypes,
    IReadOnlyList<ProfileQuestion> Bank);

/// <summary>
/// Question save rules for ConfigJson (profile-question-types.md section 2): keep only the keys of the type, then check
/// limits, patterns, choice codes, matrix rows and columns, Display sources, Reference targets and Calculations.
/// </summary>
internal static partial class ProfileQuestionConfigRules
{
    /// <summary>Questions a Reference cannot point at: they hold no answer of their own (or only staff see it).</summary>
    public static readonly IReadOnlySet<ProfileFieldType> WithoutAnswer = new HashSet<ProfileFieldType>
    {
        ProfileFieldType.Content, ProfileFieldType.Display, ProfileFieldType.Reference, ProfileFieldType.Calculation, ProfileFieldType.Hidden,
    };

    /// <summary>The keys that apply to <paramref name="type"/>, with text trimmed and blank text dropped.</summary>
    public static ProfileQuestionConfig Applicable(ProfileFieldType type, ProfileQuestionConfig? config)
    {
        var c = config ?? new ProfileQuestionConfig();
        return type switch
        {
            ProfileFieldType.ShortText => new() { MinLength = c.MinLength, MaxLength = c.MaxLength, Pattern = Blank(c.Pattern), PatternMessage = Clean(c.PatternMessage) },
            ProfileFieldType.LongText => new() { MinLength = c.MinLength, MaxLength = c.MaxLength },
            ProfileFieldType.Email => new() { Unique = c.Unique },
            ProfileFieldType.Phone => new() { PhoneCountry = Clean(c.PhoneCountry) },
            ProfileFieldType.Number => new() { Min = c.Min, Max = c.Max, Step = c.Step },
            ProfileFieldType.Decimal => new() { Min = c.Min, Max = c.Max, Decimals = c.Decimals },
            ProfileFieldType.Currency => new() { Min = c.Min, Max = c.Max, AllowCents = c.AllowCents },
            ProfileFieldType.Year => new() { Min = c.Min, Max = c.Max },
            ProfileFieldType.Date => new() { MinDate = Clean(c.MinDate), MaxDate = Clean(c.MaxDate), DateRule = Clean(c.DateRule) },
            ProfileFieldType.SingleChoice => new() { Display = Clean(c.Display), AllowedChoices = c.AllowedChoices },
            ProfileFieldType.MultiChoice => new() { AllowedChoices = c.AllowedChoices, MinSelections = c.MinSelections, MaxSelections = c.MaxSelections },
            ProfileFieldType.Ranking => new() { AllowedChoices = c.AllowedChoices, MaxItems = c.MaxItems },
            ProfileFieldType.Acknowledgement => new() { Statement = Clean(c.Statement) },
            ProfileFieldType.Signature => new() { Statement = Clean(c.Statement), MatchFact = Clean(c.MatchFact) },
            ProfileFieldType.File => new() { AcceptedFileTypes = c.AcceptedFileTypes?.Select(t => t.Trim().ToLowerInvariant()).ToList(), MaxSizeMb = c.MaxSizeMb },
            ProfileFieldType.Address => new() { AllowedStates = c.AllowedStates?.Select(s => s.Trim()).ToList(), ZipFormat = Clean(c.ZipFormat) },
            ProfileFieldType.Matrix => new()
            {
                Rows = c.Rows?.Select(CleanOption).ToList(),
                Columns = c.Columns?.Select(CleanOption).ToList(),
                MultiplePerRow = c.MultiplePerRow,
                RequireEveryRow = c.RequireEveryRow,
                LockedCells = c.LockedCells?.Select(cell => cell.Trim()).ToList(),
            },
            ProfileFieldType.Content => new() { Markdown = Clean(c.Markdown) },
            ProfileFieldType.Display => new() { Source = Clean(c.Source) },
            ProfileFieldType.Reference => new() { ReferenceKey = Clean(c.ReferenceKey) },
            ProfileFieldType.Calculation => new()
            {
                Expression = Clean(c.Expression), ResultType = Clean(c.ResultType), StoreResult = c.StoreResult, Decimals = c.Decimals,
            },
            ProfileFieldType.Hidden => new() { DefaultValue = Clean(c.DefaultValue) },
            _ => new(),
        };
    }

    /// <summary>Every problem with an applicable config, keyed <c>config.&lt;key&gt;</c>; empty when it is fine.</summary>
    public static IReadOnlyDictionary<string, string[]> Check(ProfileFieldType type, ProfileQuestionConfig c, ProfileConfigContext context)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(context);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        void Fail(string key, string message)
        {
            var name = $"config.{key}";
            errors[name] = errors.TryGetValue(name, out var existing) ? [.. existing, message] : [message];
        }

        switch (type)
        {
            case ProfileFieldType.ShortText or ProfileFieldType.LongText:
                CheckLengths(type, c, Fail);
                CheckPattern(c, Fail);
                break;
            case ProfileFieldType.Number or ProfileFieldType.Decimal or ProfileFieldType.Currency or ProfileFieldType.Year:
                CheckRange(type, c, Fail);
                break;
            case ProfileFieldType.Date:
                CheckDates(c, Fail);
                break;
            case ProfileFieldType.Phone when c.PhoneCountry is not null && !ProfileConfigLimits.PhoneCountries.Contains(c.PhoneCountry):
                Fail("phoneCountry", "Choose US or any.");
                break;
            case ProfileFieldType.SingleChoice or ProfileFieldType.MultiChoice or ProfileFieldType.Ranking:
                CheckChoices(type, c, context, Fail);
                break;
            case ProfileFieldType.File:
                CheckFile(c, context, Fail);
                break;
            case ProfileFieldType.Address:
                CheckAddress(c, Fail);
                break;
            case ProfileFieldType.Matrix:
                CheckMatrix(c, Fail);
                break;
            case ProfileFieldType.Acknowledgement or ProfileFieldType.Signature:
                CheckStatement(type, c, Fail);
                break;
            case ProfileFieldType.Content when c.Markdown is null:
                Fail("markdown", "Enter the text to show.");
                break;
            case ProfileFieldType.Display:
                CheckSource(c, context, Fail);
                break;
            case ProfileFieldType.Reference:
                CheckReference(c, context, Fail);
                break;
            case ProfileFieldType.Calculation:
                CheckCalculation(c, context, Fail);
                break;
            case ProfileFieldType.Hidden when (c.DefaultValue?.Length ?? 0) > ProfileConfigLimits.HiddenMax:
                Fail("defaultValue", $"Use {ProfileConfigLimits.HiddenMax} characters or fewer.");
                break;
        }

        return errors;
    }

    private static void CheckLengths(ProfileFieldType type, ProfileQuestionConfig c, Action<string, string> fail)
    {
        var limit = type == ProfileFieldType.ShortText ? ProfileConfigLimits.ShortTextMaxLimit : ProfileConfigLimits.LongTextMax;
        var defaultMax = type == ProfileFieldType.ShortText ? ProfileConfigLimits.ShortTextMaxDefault : ProfileConfigLimits.LongTextMax;
        if (c.MinLength is < 0 || c.MinLength > limit)
        {
            fail("minLength", $"Use a number from 0 to {limit}.");
        }

        if (c.MaxLength is < 1 || c.MaxLength > limit)
        {
            fail("maxLength", $"Use a number from 1 to {limit}.");
        }
        else if (c.MinLength > (c.MaxLength ?? defaultMax))
        {
            fail("minLength", "The shortest length cannot be more than the longest.");
        }
    }

    private static void CheckPattern(ProfileQuestionConfig c, Action<string, string> fail)
    {
        if (c.Pattern is { } pattern)
        {
            if (pattern.Length > ProfileConfigLimits.PatternMaxLength)
            {
                fail("pattern", $"Use {ProfileConfigLimits.PatternMaxLength} characters or fewer.");
            }
            else if (!Compiles(pattern))
            {
                fail("pattern", "This pattern is not a valid regular expression.");
            }
        }

        if ((c.PatternMessage?.Length ?? 0) > ProfileConfigLimits.PatternMessageMaxLength)
        {
            fail("patternMessage", $"Use {ProfileConfigLimits.PatternMessageMaxLength} characters or fewer.");
        }
    }

    private static bool Compiles(string pattern)
    {
        try
        {
            _ = new Regex(pattern, RegexOptions.ECMAScript, ProfileAnswerValidator.PatternTimeout);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static void CheckRange(ProfileFieldType type, ProfileQuestionConfig c, Action<string, string> fail)
    {
        if (type == ProfileFieldType.Year)
        {
            if (c.Min is { } min && (min < ProfileConfigLimits.YearMin || min > ProfileConfigLimits.YearMax))
            {
                fail("min", $"Use a year from {ProfileConfigLimits.YearMin} to {ProfileConfigLimits.YearMax}.");
            }

            if (c.Max is { } max && (max < ProfileConfigLimits.YearMin || max > ProfileConfigLimits.YearMax))
            {
                fail("max", $"Use a year from {ProfileConfigLimits.YearMin} to {ProfileConfigLimits.YearMax}.");
            }
        }

        if (c.Min > c.Max)
        {
            fail("min", "The lowest value cannot be more than the highest.");
        }

        if (c.Step is < 1)
        {
            fail("step", "Use a whole number of 1 or more.");
        }

        CheckDecimals(c, fail);
    }

    private static void CheckDecimals(ProfileQuestionConfig c, Action<string, string> fail)
    {
        if (c.Decimals is < 0 or > ProfileConfigLimits.DecimalsMax)
        {
            fail("decimals", $"Use a number from 0 to {ProfileConfigLimits.DecimalsMax}.");
        }
    }

    private static void CheckDates(ProfileQuestionConfig c, Action<string, string> fail)
    {
        var minOk = ProfileValues.TryParseDate(c.MinDate, out var minDate);
        var maxOk = ProfileValues.TryParseDate(c.MaxDate, out var maxDate);
        if (c.MinDate is not null && !minOk)
        {
            fail("minDate", "Enter a date as yyyy-MM-dd.");
        }

        if (c.MaxDate is not null && !maxOk)
        {
            fail("maxDate", "Enter a date as yyyy-MM-dd.");
        }

        if (minOk && maxOk && minDate > maxDate)
        {
            fail("minDate", "The earliest date cannot be after the latest.");
        }

        if (c.DateRule is not null && !ProfileConfigLimits.DateRules.Contains(c.DateRule))
        {
            fail("dateRule", "Choose any, past, pastOrToday, future or todayOrFuture.");
        }
    }

    private static void CheckChoices(ProfileFieldType type, ProfileQuestionConfig c, ProfileConfigContext context, Action<string, string> fail)
    {
        if (c.AllowedChoices is { } allowed)
        {
            if (allowed.Count == 0)
            {
                fail("allowedChoices", "Offer at least one choice, or leave the filter off.");
            }
            else if (allowed.Any(code => !context.ChoiceCodes.Contains(code)))
            {
                fail("allowedChoices", "Every choice must be an active value of the list of choices.");
            }
        }

        if (type == ProfileFieldType.SingleChoice && c.Display is not null && !ProfileConfigLimits.ChoiceDisplays.Contains(c.Display))
        {
            fail("display", "Choose auto, radio or dropdown.");
        }

        if (c.MinSelections is < 0 or > ProfileConfigLimits.SelectionsMax)
        {
            fail("minSelections", $"Use a number from 0 to {ProfileConfigLimits.SelectionsMax}.");
        }

        if (c.MaxSelections is < 0 or > ProfileConfigLimits.SelectionsMax)
        {
            fail("maxSelections", $"Use a number from 0 to {ProfileConfigLimits.SelectionsMax}.");
        }
        else if (c.MinSelections > c.MaxSelections)
        {
            fail("minSelections", "The fewest choices cannot be more than the most.");
        }

        if (c.MaxItems is < 1 or > ProfileConfigLimits.MaxItemsLimit)
        {
            fail("maxItems", $"Use a number from 1 to {ProfileConfigLimits.MaxItemsLimit}.");
        }
    }

    private static void CheckFile(ProfileQuestionConfig c, ProfileConfigContext context, Action<string, string> fail)
    {
        if (c.AcceptedFileTypes is { } types && (types.Count == 0 || types.Any(t => !context.AllowedUploadTypes.Contains(t, StringComparer.OrdinalIgnoreCase))))
        {
            fail("acceptedFileTypes", $"Choose from the allowed upload types: {string.Join(", ", context.AllowedUploadTypes)}.");
        }

        if (c.MaxSizeMb is < 1 or > ProfileConfigLimits.MaxSizeMbLimit)
        {
            fail("maxSizeMb", $"Use a number from 1 to {ProfileConfigLimits.MaxSizeMbLimit}.");
        }
    }

    private static void CheckAddress(ProfileQuestionConfig c, Action<string, string> fail)
    {
        if (c.AllowedStates is { } states && (states.Count == 0 || states.Any(s => !UsStates.All.Contains(s))))
        {
            fail("allowedStates", "Choose at least one state, using two-letter codes.");
        }

        if (c.ZipFormat is not null && !ProfileConfigLimits.ZipFormats.Contains(c.ZipFormat))
        {
            fail("zipFormat", "Choose zip5 or zip5or9.");
        }
    }

    private static void CheckMatrix(ProfileQuestionConfig c, Action<string, string> fail)
    {
        bool Valid(IReadOnlyList<ProfileMatrixOption>? options, int max) =>
            options is { Count: > 0 } list
            && list.Count <= max
            && list.All(o => o is not null && MatrixCode().IsMatch(o.Code ?? string.Empty)
                && !string.IsNullOrWhiteSpace(o.Label) && o.Label.Length <= ProfileConfigLimits.MatrixLabelMax)
            && list.Select(o => o.Code).Distinct(StringComparer.Ordinal).Count() == list.Count;

        var rowsOk = Valid(c.Rows, ProfileConfigLimits.MatrixRowsMax);
        var columnsOk = Valid(c.Columns, ProfileConfigLimits.MatrixColumnsMax);
        if (!rowsOk)
        {
            fail("rows", $"Add 1 to {ProfileConfigLimits.MatrixRowsMax} rows, each with a unique code (lowercase letters, numbers and underscores) and a label.");
        }

        if (!columnsOk)
        {
            fail("columns", $"Add 1 to {ProfileConfigLimits.MatrixColumnsMax} columns, each with a unique code (lowercase letters, numbers and underscores) and a label.");
        }

        if (rowsOk && columnsOk && c.LockedCells is { } locked)
        {
            var cells = c.Rows!.SelectMany(r => c.Columns!.Select(col => ProfileConfigLimits.MatrixCell(r.Code, col.Code))).ToHashSet(StringComparer.Ordinal);
            if (locked.Any(cell => !cells.Contains(cell)))
            {
                fail("lockedCells", "Each locked cell must be an existing row:column.");
            }
        }
    }

    private static void CheckStatement(ProfileFieldType type, ProfileQuestionConfig c, Action<string, string> fail)
    {
        if (type == ProfileFieldType.Acknowledgement && c.Statement is null)
        {
            fail("statement", "Enter the statement to agree to.");
        }
        else if ((c.Statement?.Length ?? 0) > ProfileConfigLimits.StatementMax)
        {
            fail("statement", $"Use {ProfileConfigLimits.StatementMax} characters or fewer.");
        }

        if (c.MatchFact is not null && !ProfileFacts.SignatureNames.Contains(c.MatchFact))
        {
            fail("matchFact", $"Choose {ProfileFacts.StudentFullName} or {ProfileFacts.GuardianFullName}.");
        }
    }

    private static void CheckSource(ProfileQuestionConfig c, ProfileConfigContext context, Action<string, string> fail)
    {
        if (c.Source is null)
        {
            fail("source", "Choose what to show.");
            return;
        }

        var known = ProfileFacts.Known.Contains(c.Source)
            || (c.Source.StartsWith(ProfileValues.AnswerFactPrefix, StringComparison.Ordinal)
                && c.Source[ProfileValues.AnswerFactPrefix.Length..] is var key
                && key != context.QuestionKey
                && OtherKeys(context).Contains(key));
        if (!known)
        {
            fail("source", "Show a known fact or the answer to an existing question.");
        }
    }

    private static void CheckReference(ProfileQuestionConfig c, ProfileConfigContext context, Action<string, string> fail)
    {
        if (c.ReferenceKey is null)
        {
            fail("referenceKey", "Choose the question to refer to.");
            return;
        }

        var target = context.Bank.FirstOrDefault(q => q.QuestionKey == c.ReferenceKey && q.Id != context.EditingId);
        if (c.ReferenceKey == context.QuestionKey || target is null)
        {
            fail("referenceKey", "Refer to another existing question.");
        }
        else if (!target.IsActive || target.BoundFieldPolicyId is not null || WithoutAnswer.Contains(target.FieldType))
        {
            fail("referenceKey", "Refer to an active question that holds its own answer (not a record field, text, read-only, reference, calculated or hidden question).");
        }
    }

    private static void CheckCalculation(ProfileQuestionConfig c, ProfileConfigContext context, Action<string, string> fail)
    {
        CheckDecimals(c, fail);
        if (c.ResultType is null || !ProfileCalculator.ResultTypes.Contains(c.ResultType))
        {
            fail("resultType", "Choose number, currency, text, boolean or date.");
        }

        if (c.Expression is null)
        {
            fail("expression", "Enter the calculation.");
            return;
        }

        var parsed = ProfileCalculator.Parse(c.Expression);
        if (parsed.Node is not { } node)
        {
            fail("expression", parsed.Error!);
            return;
        }

        var others = OtherKeys(context);
        var unknown = ProfileCalculator.References(node)
            .Where(name => name.Contains('.', StringComparison.Ordinal) ? !ProfileFacts.Known.Contains(name) : name != context.QuestionKey && !others.Contains(name))
            .ToList();
        if (unknown.Count > 0)
        {
            fail("expression", $"Unknown name{(unknown.Count == 1 ? string.Empty : "s")}: {string.Join(", ", unknown)}. Use known facts and existing question keys.");
        }
        else if (HasCycle(context, node))
        {
            fail("expression", "Calculations cannot refer to each other in a loop.");
        }
    }

    /// <summary>Whether the saved Calculation reaches itself through the bank's Calculations.</summary>
    private static bool HasCycle(ProfileConfigContext context, CalcNode node)
    {
        var graph = context.Bank
            .Where(q => q.Id != context.EditingId && q.FieldType == ProfileFieldType.Calculation)
            .ToDictionary(
                q => q.QuestionKey,
                q => ProfileCalculator.Parse(ProfileJson.Config(q.ConfigJson).Expression).Node is { } n ? ProfileCalculator.References(n) : [],
                StringComparer.Ordinal);
        graph[context.QuestionKey] = ProfileCalculator.References(node);

        var visited = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>(graph[context.QuestionKey]);
        while (pending.Count > 0)
        {
            var key = pending.Pop();
            if (key == context.QuestionKey)
            {
                return true;
            }

            if (visited.Add(key) && graph.TryGetValue(key, out var next))
            {
                foreach (var name in next)
                {
                    pending.Push(name);
                }
            }
        }

        return false;
    }

    private static HashSet<string> OtherKeys(ProfileConfigContext context) =>
        context.Bank.Where(q => q.Id != context.EditingId).Select(q => q.QuestionKey).ToHashSet(StringComparer.Ordinal);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>A pattern keeps its spaces; only an empty one is dropped.</summary>
    private static string? Blank(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private static ProfileMatrixOption CleanOption(ProfileMatrixOption option) =>
        option is null ? new ProfileMatrixOption(string.Empty, string.Empty) : new ProfileMatrixOption(option.Code?.Trim() ?? string.Empty, option.Label?.Trim() ?? string.Empty);

    [GeneratedRegex("^[a-z0-9_]{1,40}$")]
    private static partial Regex MatrixCode();
}
