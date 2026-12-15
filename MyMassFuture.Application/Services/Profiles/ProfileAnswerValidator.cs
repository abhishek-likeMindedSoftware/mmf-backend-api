using System.Text.RegularExpressions;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Profiles;

/// <summary>
/// Validates one answer by its field type and config, exactly as profile-question-types.md section 3 says, the same way
/// as <c>validateAnswer</c> in <c>@mmf/shared</c>: both run every case in <c>profile-answer-cases.json</c>. The result is the
/// list of error codes (<see cref="ProfileAnswerCodes"/>) in order; empty means valid.
/// </summary>
public static partial class ProfileAnswerValidator
{
    /// <summary>How long a configured pattern may run on one answer. A timeout counts as a pattern failure.</summary>
    public static readonly TimeSpan PatternTimeout = TimeSpan.FromMilliseconds(250);

    /// <summary>The slack allowed when counting decimal places of a double.</summary>
    private const double DecimalTolerance = 1e-9;

    private const int CurrencyCentsDecimals = 2;

    /// <param name="choices">The active choice codes on offer (after <c>allowedChoices</c>), for choice types.</param>
    /// <param name="value">The answer in any plain shape: JSON, text, number, boolean, a list or a map.</param>
    /// <param name="facts">Read by Signature (<c>matchFact</c>).</param>
    /// <param name="today">Today in Eastern Time, for the date rules.</param>
    /// <param name="defaultMatchFact">The name a Signature matches when <c>matchFact</c> is not set: the template audience's.</param>
    public static IReadOnlyList<string> Validate(
        ProfileFieldType type,
        ProfileQuestionConfig? config,
        IReadOnlyCollection<string>? choices,
        object? value,
        bool required,
        IReadOnlyDictionary<string, object?> facts,
        DateOnly today,
        string defaultMatchFact = ProfileFacts.StudentFullName)
    {
        ArgumentNullException.ThrowIfNull(facts);
        config ??= new ProfileQuestionConfig();
        if (type is ProfileFieldType.Content or ProfileFieldType.Display or ProfileFieldType.Calculation or ProfileFieldType.Reference)
        {
            return [];
        }

        var answer = ProfileValues.Normalize(value) is string text ? text.Trim() : ProfileValues.Normalize(value);
        if (type == ProfileFieldType.Acknowledgement)
        {
            if (IsBlank(type, answer))
            {
                return required ? [ProfileAnswerCodes.MustBeChecked] : [];
            }

            return answer is not bool isChecked ? [ProfileAnswerCodes.Type] : (isChecked || !required ? [] : [ProfileAnswerCodes.MustBeChecked]);
        }

        if (IsBlank(type, answer))
        {
            return required && type != ProfileFieldType.Hidden ? [ProfileAnswerCodes.Required] : [];
        }

        if (!HasType(type, answer))
        {
            return [ProfileAnswerCodes.Type];
        }

        var errors = new List<string>();
        switch (type)
        {
            case ProfileFieldType.ShortText:
                CheckLength(errors, (string)answer!, config.MinLength, config.MaxLength ?? ProfileConfigLimits.ShortTextMaxDefault);
                if (config.Pattern is { Length: > 0 } pattern && !MatchesWhole((string)answer!, pattern))
                {
                    errors.Add(ProfileAnswerCodes.Pattern);
                }

                break;
            case ProfileFieldType.LongText:
                CheckLength(errors, (string)answer!, config.MinLength, config.MaxLength ?? ProfileConfigLimits.LongTextMax);
                break;
            case ProfileFieldType.Email:
                var email = (string)answer!;
                Add(errors, email.Length > ProfileConfigLimits.EmailMax, ProfileAnswerCodes.TooLong);
                Add(errors, !EmailPattern().IsMatch(email), ProfileAnswerCodes.Email);
                break;
            case ProfileFieldType.Phone:
                var anyCountry = config.PhoneCountry == ProfileConfigLimits.PhoneAny;
                Add(errors, !(anyCountry ? AnyPhonePattern() : UsPhonePattern()).IsMatch((string)answer!), ProfileAnswerCodes.Phone);
                break;
            case ProfileFieldType.Number:
                var whole = (double)answer!;
                Add(errors, !IsWhole(whole), ProfileAnswerCodes.WholeNumber);
                CheckRange(errors, whole, config.Min, config.Max);
                Add(errors, config.Step is > 0 and var step && (whole - (double)(config.Min ?? 0)) % step != 0, ProfileAnswerCodes.Step);
                break;
            case ProfileFieldType.Decimal:
                var number = (double)answer!;
                Add(errors, HasMorePlaces(number, config.Decimals ?? ProfileConfigLimits.DecimalsDefault), ProfileAnswerCodes.Decimals);
                CheckRange(errors, number, config.Min, config.Max);
                break;
            case ProfileFieldType.Currency:
                var amount = (double)answer!;
                if (config.AllowCents == true)
                {
                    Add(errors, HasMorePlaces(amount, CurrencyCentsDecimals), ProfileAnswerCodes.Decimals);
                }
                else
                {
                    Add(errors, !IsWhole(amount), ProfileAnswerCodes.WholeDollars);
                }

                CheckRange(errors, amount, config.Min ?? ProfileConfigLimits.CurrencyMinDefault, config.Max);
                break;
            case ProfileFieldType.Year:
                var year = (double)answer!;
                Add(errors, !IsWhole(year), ProfileAnswerCodes.WholeNumber);
                Add(errors, year < ProfileConfigLimits.YearMin || year > ProfileConfigLimits.YearMax, ProfileAnswerCodes.Year);
                CheckRange(errors, year, config.Min, config.Max);
                break;
            case ProfileFieldType.Date:
                CheckDate(errors, (string)answer!, config, today);
                break;
            case ProfileFieldType.SingleChoice:
                Add(errors, !(choices ?? []).Contains((string)answer!), ProfileAnswerCodes.Choice);
                break;
            case ProfileFieldType.MultiChoice:
                var picked = TextItems(answer);
                Add(errors, !AllOffered(picked, choices), ProfileAnswerCodes.Choice);
                Add(errors, config.MinSelections is { } least && picked.Count < least, ProfileAnswerCodes.MinSelections);
                Add(errors, config.MaxSelections is { } most && picked.Count > most, ProfileAnswerCodes.MaxSelections);
                break;
            case ProfileFieldType.Ranking:
                var ranked = TextItems(answer);
                Add(errors, !AllOffered(ranked, choices), ProfileAnswerCodes.Choice);
                Add(errors, config.MaxItems is { } items && ranked.Count > items, ProfileAnswerCodes.MaxItems);
                break;
            case ProfileFieldType.Signature:
                var signed = (string)answer!;
                Add(errors, signed.Length > ProfileConfigLimits.SignatureMax, ProfileAnswerCodes.TooLong);
                var name = ProfileValues.Normalize(facts.GetValueOrDefault(config.MatchFact ?? defaultMatchFact)) as string;
                Add(errors, string.IsNullOrWhiteSpace(name) || SignatureForm(signed) != SignatureForm(name), ProfileAnswerCodes.Signature);
                break;
            case ProfileFieldType.Hidden:
                Add(errors, ((string)answer!).Length > ProfileConfigLimits.HiddenMax, ProfileAnswerCodes.TooLong);
                break;
            case ProfileFieldType.Address:
                CheckAddress(errors, (IReadOnlyDictionary<string, object?>)answer!, config);
                break;
            case ProfileFieldType.Matrix:
                CheckMatrix(errors, (IReadOnlyDictionary<string, object?>)answer!, config);
                break;
        }

        return errors;
    }

    /// <summary>Whether <paramref name="pattern"/> matches the whole of <paramref name="text"/> (ECMAScript syntax).</summary>
    public static bool MatchesWhole(string text, string pattern)
    {
        try
        {
            return Regex.IsMatch(text, $"^(?:{pattern})$", RegexOptions.ECMAScript, PatternTimeout);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            // A stored pattern that no longer compiles fails closed: question saves reject such patterns.
            return false;
        }
    }

    private static bool IsBlank(ProfileFieldType type, object? value) => value switch
    {
        null => true,
        _ when type == ProfileFieldType.Toggle => false,
        string text => text.Length == 0,
        IReadOnlyList<object?> list => list.Count == 0,
        IReadOnlyDictionary<string, object?> map when type == ProfileFieldType.Address =>
            ProfileConfigLimits.AddressParts.All(part => map.GetValueOrDefault(part) is null || (map[part] is string s && string.IsNullOrWhiteSpace(s))),
        IReadOnlyDictionary<string, object?> map when type == ProfileFieldType.Matrix =>
            map.Values.All(row => row is IReadOnlyList<object?> { Count: 0 }),
        _ => false,
    };

    private static bool HasType(ProfileFieldType type, object? value) => type switch
    {
        ProfileFieldType.Number or ProfileFieldType.Decimal or ProfileFieldType.Currency or ProfileFieldType.Year => value is double,
        ProfileFieldType.YesNo or ProfileFieldType.Toggle => value is bool,
        ProfileFieldType.MultiChoice or ProfileFieldType.Ranking => IsTextList(value),
        ProfileFieldType.Address => value is IReadOnlyDictionary<string, object?> map
            && ProfileConfigLimits.AddressParts.All(part => map.GetValueOrDefault(part) is null or string),
        ProfileFieldType.Matrix => value is IReadOnlyDictionary<string, object?> rows && rows.Values.All(IsTextList),
        _ => value is string,
    };

    private static bool IsTextList(object? value) => value is IReadOnlyList<object?> list && list.All(item => item is string);

    private static List<string> TextItems(object? value) => ((IReadOnlyList<object?>)value!).Cast<string>().ToList();

    private static bool AllOffered(IReadOnlyList<string> codes, IReadOnlyCollection<string>? choices) =>
        codes.Distinct(StringComparer.Ordinal).Count() == codes.Count && codes.All(code => (choices ?? []).Contains(code));

    private static void Add(List<string> errors, bool failed, string code)
    {
        if (failed)
        {
            errors.Add(code);
        }
    }

    private static void CheckLength(List<string> errors, string text, int? minLength, int maxLength)
    {
        Add(errors, minLength is { } min && text.Length < min, ProfileAnswerCodes.TooShort);
        Add(errors, text.Length > maxLength, ProfileAnswerCodes.TooLong);
    }

    private static void CheckRange(List<string> errors, double value, decimal? min, decimal? max)
    {
        Add(errors, min is { } low && value < (double)low, ProfileAnswerCodes.Min);
        Add(errors, max is { } high && value > (double)high, ProfileAnswerCodes.Max);
    }

    private static bool IsWhole(double value) => Math.Floor(value) == value;

    /// <summary><c>abs(v·10^d − round(v·10^d)) &gt; 1e-9</c>, rounding half up as JavaScript's Math.round does.</summary>
    private static bool HasMorePlaces(double value, int decimals)
    {
        var scaled = value * Math.Pow(10, decimals);
        return Math.Abs(scaled - Math.Floor(scaled + 0.5)) > DecimalTolerance;
    }

    private static void CheckDate(List<string> errors, string text, ProfileQuestionConfig config, DateOnly today)
    {
        if (!ProfileValues.TryParseDate(text, out var date))
        {
            errors.Add(ProfileAnswerCodes.Date);
            return;
        }

        Add(errors, ProfileValues.TryParseDate(config.MinDate, out var minDate) && date < minDate, ProfileAnswerCodes.Min);
        Add(errors, ProfileValues.TryParseDate(config.MaxDate, out var maxDate) && date > maxDate, ProfileAnswerCodes.Max);
        Add(errors, (config.DateRule == ProfileConfigLimits.DatePast && date >= today)
            || (config.DateRule == ProfileConfigLimits.DatePastOrToday && date > today), ProfileAnswerCodes.DatePast);
        Add(errors, (config.DateRule == ProfileConfigLimits.DateFuture && date <= today)
            || (config.DateRule == ProfileConfigLimits.DateTodayOrFuture && date < today), ProfileAnswerCodes.DateFuture);
    }

    private static void CheckAddress(List<string> errors, IReadOnlyDictionary<string, object?> address, ProfileQuestionConfig config)
    {
        string Part(string name) => (address.GetValueOrDefault(name) as string)?.Trim() ?? string.Empty;
        var line1 = Part(ProfileConfigLimits.AddressLine1);
        var line2 = Part(ProfileConfigLimits.AddressLine2);
        var city = Part(ProfileConfigLimits.AddressCity);
        var state = Part(ProfileConfigLimits.AddressState);
        var postalCode = Part(ProfileConfigLimits.AddressPostalCode);
        var allowed = config.AllowedStates is { Count: > 0 } states ? states : UsStates.Codes;
        var zipPattern = config.ZipFormat == ProfileConfigLimits.Zip5 ? Zip5Pattern() : Zip5Or9Pattern();

        Add(errors, line1.Length == 0, ProfileAnswerCodes.AddressLine1);
        Add(errors, line1.Length > ProfileConfigLimits.AddressLineMax || line2.Length > ProfileConfigLimits.AddressLineMax
            || city.Length > ProfileConfigLimits.CityMax, ProfileAnswerCodes.TooLong);
        Add(errors, city.Length == 0, ProfileAnswerCodes.AddressCity);
        Add(errors, state.Length == 0 || !allowed.Contains(state, StringComparer.Ordinal), ProfileAnswerCodes.AddressState);
        Add(errors, postalCode.Length == 0 || !zipPattern.IsMatch(postalCode), ProfileAnswerCodes.AddressPostalCode);
    }

    private static void CheckMatrix(List<string> errors, IReadOnlyDictionary<string, object?> matrix, ProfileQuestionConfig config)
    {
        var rows = (config.Rows ?? []).Select(r => r.Code).ToHashSet(StringComparer.Ordinal);
        var columns = (config.Columns ?? []).Select(c => c.Code).ToHashSet(StringComparer.Ordinal);
        var locked = (config.LockedCells ?? []).ToHashSet(StringComparer.Ordinal);
        bool unknownCell = false, lockedCell = false, badRow = false;
        foreach (var (row, cells) in matrix)
        {
            var chosen = ((IReadOnlyList<object?>)cells!).Cast<string>().ToList();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            unknownCell |= !rows.Contains(row) || chosen.Any(column => !columns.Contains(column) || !seen.Add(column));
            lockedCell |= chosen.Any(column => locked.Contains(ProfileConfigLimits.MatrixCell(row, column)));
            badRow |= config.MultiplePerRow == false && chosen.Count > 1;
        }

        badRow |= config.RequireEveryRow == true
            && rows.Any(row => matrix.GetValueOrDefault(row) is not IReadOnlyList<object?> { Count: > 0 });
        Add(errors, unknownCell, ProfileAnswerCodes.MatrixCell);
        Add(errors, lockedCell, ProfileAnswerCodes.MatrixLocked);
        Add(errors, badRow, ProfileAnswerCodes.MatrixRow);
    }

    /// <summary>Trimmed, inner spaces collapsed and lower-cased, so "  maya   SANTOS " signs as "Maya Santos".</summary>
    private static string SignatureForm(string name) => Whitespace().Replace(name.Trim(), " ").ToLowerInvariant();

    [GeneratedRegex(@"^[^\s@]+@[^\s@]+\.[^\s@]+$")]
    private static partial Regex EmailPattern();

    [GeneratedRegex("^\\+1[2-9][0-9]{2}[2-9][0-9]{6}$")]
    private static partial Regex UsPhonePattern();

    [GeneratedRegex("^\\+[1-9][0-9]{7,14}$")]
    private static partial Regex AnyPhonePattern();

    [GeneratedRegex("^[0-9]{5}$")]
    private static partial Regex Zip5Pattern();

    [GeneratedRegex("^[0-9]{5}(-[0-9]{4})?$")]
    private static partial Regex Zip5Or9Pattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
