using System.Text;

namespace MyMassFuture.Application.Common;

/// <summary>
/// Reads and writes CSV as RFC 4180 describes it: comma-separated, double quotes around values that hold commas,
/// quotes or line breaks, and <c>""</c> for a quote inside them. Used by offer file uploads, grid exports and the seed.
/// </summary>
public static class Csv
{
    private const char Quote = '"';
    private const char Separator = ',';

    /// <summary>
    /// Every record of <paramref name="text"/> as its trimmed fields. A leading byte order mark is ignored, and blank lines are
    /// skipped. Line breaks inside quoted values are kept.
    /// </summary>
    /// <exception cref="FormatException">A quoted value is not closed.</exception>
    public static IReadOnlyList<IReadOnlyList<string>> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var records = new List<IReadOnlyList<string>>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        var start = text.Length > 0 && text[0] == '﻿' ? 1 : 0;

        for (var i = start; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == Quote && i + 1 < text.Length && text[i + 1] == Quote)
                {
                    field.Append(Quote);
                    i++;
                }
                else if (c == Quote)
                {
                    quoted = false;
                }
                else
                {
                    field.Append(c);
                }

                continue;
            }

            switch (c)
            {
                case Quote:
                    quoted = true;
                    break;
                case Separator:
                    fields.Add(field.ToString().Trim());
                    field.Clear();
                    break;
                case '\r' or '\n':
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        i++;
                    }

                    EndRecord(records, fields, field);
                    break;
                default:
                    field.Append(c);
                    break;
            }
        }

        if (quoted)
        {
            throw new FormatException("A quoted value is not closed.");
        }

        EndRecord(records, fields, field);
        return records;
    }

    /// <summary>
    /// One value written for CSV: quoted when it holds a comma, quote or line break. With <paramref name="guardFormula"/>, a
    /// value starting with <c>= + - @</c>, a tab or a carriage return gets a leading apostrophe so spreadsheets do not run it.
    /// </summary>
    public static string Field(string value, bool guardFormula = false)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (guardFormula && value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            value = "'" + value;
        }

        return value.AsSpan().IndexOfAny(",\"\r\n") >= 0 ? Quote + value.Replace("\"", "\"\"", StringComparison.Ordinal) + Quote : value;
    }

    /// <summary>One CSV line of <paramref name="values"/>, without the line break.</summary>
    public static string Line(IEnumerable<string> values) => string.Join(Separator, values.Select(v => Field(v)));

    private static void EndRecord(List<IReadOnlyList<string>> records, List<string> fields, StringBuilder field)
    {
        fields.Add(field.ToString().Trim());
        field.Clear();
        if (fields.Count > 1 || fields[0].Length > 0)
        {
            records.Add([.. fields]);
        }

        fields.Clear();
    }
}
