using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using MyMassFuture.Shared.DTOs.Profiles;

namespace MyMassFuture.Application.Services.Profiles;

/// <summary>
/// The calculation language of profile-question-types.md section 4: a tokenizer and recursive-descent parser to an AST,
/// and an evaluator over the facts. It works on IEEE doubles, like <c>evaluateCalculation</c> in <c>@mmf/shared</c>, and
/// both run every case in <c>profile-calculation-cases.json</c>. There are no loops or assignments, and nothing but the
/// facts can be read; anything that does not fit gives null rather than an error.
/// </summary>
internal static class ProfileCalculator
{
    public const int ExpressionMaxLength = 1000;
    public const int DefaultDecimals = 2;
    public const int RoundMaxDigits = 10;

    public const string ResultNumber = "number";
    public const string ResultCurrency = "currency";
    public const string ResultText = "text";
    public const string ResultBoolean = "boolean";
    public const string ResultDate = "date";

    public static readonly IReadOnlySet<string> ResultTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        ResultNumber, ResultCurrency, ResultText, ResultBoolean, ResultDate,
    };

    private const string ListSeparator = ", ";

    /// <summary>Parsed expressions are cached by text; saved expressions are a small set, and the cap keeps it bounded.</summary>
    private const int CacheMax = 1000;

    private static readonly ConcurrentDictionary<string, CalcParseResult> Cache = new(StringComparer.Ordinal);

    /// <summary>Function names with their least and most argument counts.</summary>
    private static readonly Dictionary<string, (int Min, int Max)> Functions = new(StringComparer.Ordinal)
    {
        ["if"] = (3, 3),
        ["sum"] = (1, int.MaxValue),
        ["min"] = (1, int.MaxValue),
        ["max"] = (1, int.MaxValue),
        ["round"] = (1, 2),
        ["floor"] = (1, 1),
        ["ceil"] = (1, 1),
        ["abs"] = (1, 1),
        ["count"] = (1, 1),
        ["len"] = (1, 1),
        ["contains"] = (2, 2),
        ["coalesce"] = (1, int.MaxValue),
        ["concat"] = (1, int.MaxValue),
        ["upper"] = (1, 1),
        ["lower"] = (1, 1),
        ["today"] = (0, 0),
        ["year"] = (1, 1),
        ["age"] = (1, 1),
        ["years_between"] = (2, 2),
    };

    /// <summary>The AST of <paramref name="expression"/>, or the reason it does not parse.</summary>
    public static CalcParseResult Parse(string? expression)
    {
        var text = expression ?? string.Empty;
        if (Cache.TryGetValue(text, out var cached))
        {
            return cached;
        }

        CalcParseResult result;
        if (text.Length > ExpressionMaxLength)
        {
            result = new CalcParseResult(null, $"Use {ExpressionMaxLength} characters or fewer.");
        }
        else
        {
            try
            {
                result = new CalcParseResult(new Parser(Tokenize(text)).ParseAll(), null);
            }
            catch (CalcSyntaxException ex)
            {
                result = new CalcParseResult(null, ex.Message);
            }
        }

        if (Cache.Count < CacheMax)
        {
            Cache.TryAdd(text, result);
        }

        return result;
    }

    /// <summary>Every name read with <c>{name}</c>, in order of first use.</summary>
    public static IReadOnlyList<string> References(CalcNode node)
    {
        var names = new List<string>();
        void Visit(CalcNode n)
        {
            switch (n)
            {
                case CalcFact fact when !names.Contains(fact.Name):
                    names.Add(fact.Name);
                    break;
                case CalcUnary unary:
                    Visit(unary.Operand);
                    break;
                case CalcBinary binary:
                    Visit(binary.Left);
                    Visit(binary.Right);
                    break;
                case CalcCall call:
                    call.Arguments.ToList().ForEach(Visit);
                    break;
            }
        }

        Visit(node);
        return names;
    }

    /// <summary>A question key for a plain name, a fact for a dotted one: <c>{household_income}</c> reads <c>answer:household_income</c>.</summary>
    public static string FactFor(string name) => name.Contains('.', StringComparison.Ordinal) ? name : ProfileValues.AnswerFact(name);

    /// <summary>The value of the expression: null, a double, text, a boolean or a list.</summary>
    public static object? Evaluate(CalcNode node, IReadOnlyDictionary<string, object?> facts, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return node switch
        {
            CalcLiteral literal => literal.Value,
            CalcFact fact => Read(facts, fact.Name),
            CalcUnary { Op: "-" } unary => Evaluate(unary.Operand, facts, today) is double number ? -number : null,
            CalcUnary unary => Evaluate(unary.Operand, facts, today) is not true,
            CalcBinary { Op: "and" } binary => Evaluate(binary.Left, facts, today) is true && Evaluate(binary.Right, facts, today) is true,
            CalcBinary { Op: "or" } binary => Evaluate(binary.Left, facts, today) is true || Evaluate(binary.Right, facts, today) is true,
            CalcBinary binary => Binary(binary.Op, Evaluate(binary.Left, facts, today), Evaluate(binary.Right, facts, today)),
            CalcCall call => Call(call, facts, today),
            _ => null,
        };
    }

    /// <summary>Applies the result type (section 4, "Result type").</summary>
    public static object? Convert(object? value, string? resultType, int? decimals) => resultType switch
    {
        ResultNumber => value is double number ? Round(number, decimals ?? DefaultDecimals) : null,
        ResultCurrency => value is double amount ? Round(amount, 0) : null,
        ResultText => value is null ? null : Text(value) is { Length: > 0 } text ? text : null,
        ResultBoolean => value as bool?,
        ResultDate => value is string date && ProfileValues.TryParseDate(date, out _) ? date : null,
        _ => null,
    };

    /// <summary>Parses, evaluates and converts a Calculation's expression; null when it does not parse.</summary>
    public static object? Calculate(ProfileQuestionConfig config, IReadOnlyDictionary<string, object?> facts, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(config);
        return Parse(config.Expression).Node is { } node ? Convert(Evaluate(node, facts, today), config.ResultType, config.Decimals) : null;
    }

    /// <summary><c>sign(x) · floor(|x| · 10^d + 0.5) / 10^d</c>, never negative zero.</summary>
    public static double Round(double value, int digits)
    {
        var scale = Math.Pow(10, digits);
        var rounded = Math.Sign(value) * Math.Floor(Math.Abs(value) * scale + 0.5) / scale;
        return rounded == 0 ? 0 : rounded;
    }

    /// <summary>The text of a value: null is empty, numbers as JavaScript writes them, booleans true and false, lists joined.</summary>
    public static string Text(object? value) => value switch
    {
        null => string.Empty,
        string text => text,
        double number => FormatNumber(number),
        bool flag => flag ? "true" : "false",
        IReadOnlyList<object?> list => string.Join(ListSeparator, list.Select(Text)),
        _ => string.Empty,
    };

    /// <summary>The shortest round-trip text of a double, in JavaScript's Number.prototype.toString form (never "-0").</summary>
    public static string FormatNumber(double value)
    {
        if (double.IsNaN(value))
        {
            return "NaN";
        }

        if (double.IsInfinity(value))
        {
            return value > 0 ? "Infinity" : "-Infinity";
        }

        if (value == 0)
        {
            return "0";
        }

        // "R" gives the shortest round-trip digits, as "123.45", "1E+16" or "1.2345E-07".
        var roundTrip = Math.Abs(value).ToString("R", CultureInfo.InvariantCulture);
        var exponentAt = roundTrip.IndexOf('E', StringComparison.Ordinal);
        var mantissa = exponentAt < 0 ? roundTrip : roundTrip[..exponentAt];
        var exponent = exponentAt < 0 ? 0 : int.Parse(roundTrip[(exponentAt + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        var dot = mantissa.IndexOf('.', StringComparison.Ordinal);
        var digits = mantissa.Replace(".", string.Empty, StringComparison.Ordinal);
        var point = (dot < 0 ? mantissa.Length : dot) + exponent;
        var leadingZeros = digits.Length - digits.TrimStart('0').Length;
        digits = digits.Trim('0');
        point -= leadingZeros;

        // value = 0.digits × 10^point (ECMAScript Number::toString).
        var k = digits.Length;
        var builder = new StringBuilder(value < 0 ? "-" : string.Empty);
        if (k <= point && point <= 21)
        {
            builder.Append(digits).Append('0', point - k);
        }
        else if (point > 0 && point <= 21)
        {
            builder.Append(digits, 0, point).Append('.').Append(digits, point, k - point);
        }
        else if (point > -6 && point <= 0)
        {
            builder.Append("0.").Append('0', -point).Append(digits);
        }
        else
        {
            var e = point - 1;
            builder.Append(digits[0]);
            if (k > 1)
            {
                builder.Append('.').Append(digits, 1, k - 1);
            }

            builder.Append('e').Append(e >= 0 ? '+' : '-').Append(Math.Abs(e).ToString(CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    private static object? Read(IReadOnlyDictionary<string, object?> facts, string name) =>
        ProfileValues.Normalize(facts.GetValueOrDefault(FactFor(name))) switch
        {
            IReadOnlyDictionary<string, object?> => null,
            var value => value,
        };

    private static object? Binary(string op, object? left, object? right) => op switch
    {
        "=" => AreEqual(left, right),
        "!=" => !AreEqual(left, right),
        "<" or "<=" or ">" or ">=" => Compare(op, left, right),
        "&" => Text(left) + Text(right),
        _ when left is double a && right is double b => op switch
        {
            "+" => a + b,
            "-" => a - b,
            "*" => a * b,
            "/" => b == 0 ? null : a / b,
            _ => null,
        },
        _ => null,
    };

    private static bool AreEqual(object? left, object? right) => (left, right) switch
    {
        (null, null) => true,
        (double a, double b) => a == b,
        (string a, string b) => string.Equals(a, b, StringComparison.Ordinal),
        (bool a, bool b) => a == b,
        _ => false,
    };

    private static bool Compare(string op, object? left, object? right)
    {
        int? order = (left, right) switch
        {
            (double a, double b) when !double.IsNaN(a) && !double.IsNaN(b) => a.CompareTo(b),
            (string a, string b) => string.CompareOrdinal(a, b),
            _ => null,
        };
        return order is { } o && op switch
        {
            "<" => o < 0,
            "<=" => o <= 0,
            ">" => o > 0,
            _ => o >= 0,
        };
    }

    private static object? Call(CalcCall call, IReadOnlyDictionary<string, object?> facts, DateOnly today)
    {
        object? Arg(int i) => Evaluate(call.Arguments[i], facts, today);
        IEnumerable<object?> All() => call.Arguments.Select(a => Evaluate(a, facts, today));
        IEnumerable<double> Numbers() => All().OfType<double>();

        switch (call.Name)
        {
            case "if":
                return Arg(0) is true ? Arg(1) : Arg(2);
            case "sum":
                return Numbers().Sum();
            case "min":
                return Numbers().Select(n => (double?)n).Min();
            case "max":
                return Numbers().Select(n => (double?)n).Max();
            case "round":
                var digits = call.Arguments.Count > 1 ? Arg(1) : 0d;
                return Arg(0) is double x && digits is double d && d >= 0 && d <= RoundMaxDigits && Math.Floor(d) == d ? Round(x, (int)d) : null;
            case "floor":
                return Arg(0) is double f ? Math.Floor(f) : null;
            case "ceil":
                return Arg(0) is double c ? Math.Ceiling(c) : null;
            case "abs":
                return Arg(0) is double a ? Math.Abs(a) : null;
            case "count":
                return Arg(0) switch
                {
                    null => 0d,
                    IReadOnlyList<object?> list => (double)list.Count,
                    _ => 1d,
                };
            case "len":
                return (double)Text(Arg(0)).Length;
            case "contains":
                var needle = Arg(1);
                return Arg(0) is IReadOnlyList<object?> items && items.Any(item => AreEqual(item, needle));
            case "coalesce":
                return All().FirstOrDefault(v => v is not (null or "") && v is not IReadOnlyList<object?> { Count: 0 });
            case "concat":
                return string.Concat(All().Select(Text));
            case "upper":
                return Text(Arg(0)).ToUpperInvariant();
            case "lower":
                return Text(Arg(0)).ToLowerInvariant();
            case "today":
                return ProfileValues.FormatDate(today);
            case "year":
                return Date(Arg(0)) is { } date ? (double)date.Year : null;
            case "years_between":
                return YearsBetween(Date(Arg(0)), Date(Arg(1)));
            case "age":
                var born = Date(Arg(0));
                return born is { } b && b <= today ? YearsBetween(b, today) : null;
            default:
                return null;
        }
    }

    private static DateOnly? Date(object? value) =>
        value is string text && ProfileValues.TryParseDate(text, out var date) ? date : null;

    private static double? YearsBetween(DateOnly? from, DateOnly? to)
    {
        if (from is not { } a || to is not { } b)
        {
            return null;
        }

        var years = b.Year - a.Year;
        return b.Month < a.Month || (b.Month == a.Month && b.Day < a.Day) ? years - 1 : years;
    }

    // ---------- tokens ----------

    private enum TokenKind { Number, Text, Fact, Word, Symbol, End }

    private readonly record struct Token(TokenKind Kind, string Text, double Number = 0);

    private static List<Token> Tokenize(string text)
    {
        var tokens = new List<Token>();
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (char.IsAsciiDigit(c))
            {
                var start = i;
                while (i < text.Length && char.IsAsciiDigit(text[i]))
                {
                    i++;
                }

                if (i < text.Length && text[i] == '.')
                {
                    i++;
                    if (i >= text.Length || !char.IsAsciiDigit(text[i]))
                    {
                        throw new CalcSyntaxException("A number needs digits after its decimal point.");
                    }

                    while (i < text.Length && char.IsAsciiDigit(text[i]))
                    {
                        i++;
                    }
                }

                var literal = text[start..i];
                tokens.Add(new Token(TokenKind.Number, literal, double.Parse(literal, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture)));
            }
            else if (c == '\'')
            {
                var value = new StringBuilder();
                i++;
                while (true)
                {
                    if (i >= text.Length)
                    {
                        throw new CalcSyntaxException("Close the text with a single quote.");
                    }

                    if (text[i] == '\'')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '\'')
                        {
                            value.Append('\'');
                            i += 2;
                            continue;
                        }

                        i++;
                        break;
                    }

                    value.Append(text[i++]);
                }

                tokens.Add(new Token(TokenKind.Text, value.ToString()));
            }
            else if (c == '{')
            {
                var start = ++i;
                while (i < text.Length && IsNameChar(text[i]))
                {
                    i++;
                }

                if (i == start || i >= text.Length || text[i] != '}')
                {
                    throw new CalcSyntaxException("Write a name in braces, such as {household_income}.");
                }

                tokens.Add(new Token(TokenKind.Fact, text[start..i]));
                i++;
            }
            else if (char.IsAsciiLetter(c) || c == '_')
            {
                var start = i;
                while (i < text.Length && (char.IsAsciiLetterOrDigit(text[i]) || text[i] == '_'))
                {
                    i++;
                }

                tokens.Add(new Token(TokenKind.Word, text[start..i]));
            }
            else
            {
                var two = i + 1 < text.Length ? text.Substring(i, 2) : null;
                if (two is "!=" or "<=" or ">=")
                {
                    tokens.Add(new Token(TokenKind.Symbol, two));
                    i += 2;
                }
                else if ("=<>&+-*/(),".Contains(c, StringComparison.Ordinal))
                {
                    tokens.Add(new Token(TokenKind.Symbol, c.ToString()));
                    i++;
                }
                else
                {
                    throw new CalcSyntaxException($"\"{c}\" is not allowed.");
                }
            }
        }

        tokens.Add(new Token(TokenKind.End, string.Empty));
        return tokens;
    }

    private static bool IsNameChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '_' or '.';

    // ---------- parser (operators lowest first: or, and, not, comparisons, &, + -, * /, unary -) ----------

    private sealed class Parser(List<Token> tokens)
    {
        private int _position;

        private Token Current => tokens[_position];

        public CalcNode ParseAll()
        {
            var node = Or();
            if (Current.Kind != TokenKind.End)
            {
                throw new CalcSyntaxException($"Unexpected \"{Current.Text}\".");
            }

            return node;
        }

        private bool IsWord(string word) => Current.Kind == TokenKind.Word && Current.Text == word;

        private bool IsSymbol(params string[] symbols) => Current.Kind == TokenKind.Symbol && symbols.Contains(Current.Text);

        private string Take() => tokens[_position++].Text;

        private void Expect(string symbol)
        {
            if (!IsSymbol(symbol))
            {
                throw new CalcSyntaxException(Current.Kind == TokenKind.End ? $"Missing \"{symbol}\"." : $"Expected \"{symbol}\", not \"{Current.Text}\".");
            }

            _position++;
        }

        private CalcNode Or()
        {
            var node = And();
            while (IsWord("or"))
            {
                _position++;
                node = new CalcBinary("or", node, And());
            }

            return node;
        }

        private CalcNode And()
        {
            var node = Not();
            while (IsWord("and"))
            {
                _position++;
                node = new CalcBinary("and", node, Not());
            }

            return node;
        }

        private CalcNode Not()
        {
            if (IsWord("not"))
            {
                _position++;
                return new CalcUnary("not", Not());
            }

            return Comparison();
        }

        private CalcNode Comparison()
        {
            var node = Join();
            while (IsSymbol("=", "!=", "<", "<=", ">", ">="))
            {
                var op = Take();
                node = new CalcBinary(op, node, Join());
            }

            return node;
        }

        private CalcNode Join()
        {
            var node = Additive();
            while (IsSymbol("&"))
            {
                _position++;
                node = new CalcBinary("&", node, Additive());
            }

            return node;
        }

        private CalcNode Additive()
        {
            var node = Multiplicative();
            while (IsSymbol("+", "-"))
            {
                var op = Take();
                node = new CalcBinary(op, node, Multiplicative());
            }

            return node;
        }

        private CalcNode Multiplicative()
        {
            var node = Unary();
            while (IsSymbol("*", "/"))
            {
                var op = Take();
                node = new CalcBinary(op, node, Unary());
            }

            return node;
        }

        private CalcNode Unary()
        {
            if (IsSymbol("-"))
            {
                _position++;
                return new CalcUnary("-", Unary());
            }

            return Primary();
        }

        private CalcNode Primary()
        {
            var token = Current;
            switch (token.Kind)
            {
                case TokenKind.Number:
                    _position++;
                    return new CalcLiteral(token.Number);
                case TokenKind.Text:
                    _position++;
                    return new CalcLiteral(token.Text);
                case TokenKind.Fact:
                    _position++;
                    return new CalcFact(token.Text);
                case TokenKind.Symbol when token.Text == "(":
                    _position++;
                    var inner = Or();
                    Expect(")");
                    return inner;
                case TokenKind.Word:
                    return Word();
                case TokenKind.End:
                    throw new CalcSyntaxException("The expression ends too soon.");
                default:
                    throw new CalcSyntaxException($"Unexpected \"{token.Text}\".");
            }
        }

        private CalcNode Word()
        {
            var name = Take();
            switch (name)
            {
                case "true":
                    return new CalcLiteral(true);
                case "false":
                    return new CalcLiteral(false);
                case "null":
                    return new CalcLiteral(null);
            }

            if (!Functions.TryGetValue(name, out var arity))
            {
                throw new CalcSyntaxException($"\"{name}\" is not a function. Names of answers go in braces.");
            }

            Expect("(");
            var arguments = new List<CalcNode>();
            if (!IsSymbol(")"))
            {
                arguments.Add(Or());
                while (IsSymbol(","))
                {
                    _position++;
                    arguments.Add(Or());
                }
            }

            Expect(")");
            if (arguments.Count < arity.Min || arguments.Count > arity.Max)
            {
                throw new CalcSyntaxException($"{name}() does not take {arguments.Count} value{(arguments.Count == 1 ? string.Empty : "s")}.");
            }

            return new CalcCall(name, arguments);
        }
    }

    private sealed class CalcSyntaxException(string message) : Exception(message);
}

/// <summary>A parsed expression (<see cref="Node"/>) or why it does not parse (<see cref="Error"/>).</summary>
internal sealed record CalcParseResult(CalcNode? Node, string? Error);

internal abstract record CalcNode;

internal sealed record CalcLiteral(object? Value) : CalcNode;

/// <summary><c>{name}</c>: a fact when the name has a dot, otherwise a question's answer.</summary>
internal sealed record CalcFact(string Name) : CalcNode;

internal sealed record CalcUnary(string Op, CalcNode Operand) : CalcNode;

internal sealed record CalcBinary(string Op, CalcNode Left, CalcNode Right) : CalcNode;

internal sealed record CalcCall(string Name, IReadOnlyList<CalcNode> Arguments) : CalcNode;
