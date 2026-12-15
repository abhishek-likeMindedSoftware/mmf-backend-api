using System.Globalization;
using System.Text;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>Reads the seed CSV files: a header row, comma-separated, double quotes around values that hold commas.</summary>
internal static class SeedCsv
{
    public static async Task<IReadOnlyList<SeedCsvRow>> ReadAsync(string directory, string fileName, CancellationToken cancellationToken)
    {
        var path = Path.Combine(directory, fileName);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Seed file {fileName} was not found in {directory}.", path);
        }

        var lines = (await File.ReadAllLinesAsync(path, Encoding.UTF8, cancellationToken))
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .ToList();
        if (lines.Count == 0)
        {
            return [];
        }

        var header = Split(lines[0]);
        return lines.Skip(1).Select((line, index) =>
        {
            var values = Split(line);
            if (values.Count != header.Count)
            {
                throw new FormatException($"{fileName} line {index + 2} has {values.Count} values; the header has {header.Count}.");
            }

            return new SeedCsvRow(fileName, index + 2, header.Zip(values).ToDictionary(p => p.First, p => p.Second, StringComparer.OrdinalIgnoreCase));
        }).ToList();
    }

    private static List<string> Split(string line)
    {
        var values = new List<string>();
        var current = new StringBuilder();
        var quoted = false;

        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    current.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == ',')
            {
                values.Add(current.ToString().Trim());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        values.Add(current.ToString().Trim());
        return values;
    }
}

/// <summary>One CSV row by column name, with typed readers that name the file and line when a value is wrong.</summary>
internal sealed class SeedCsvRow
{
    private readonly string _fileName;
    private readonly int _line;
    private readonly IReadOnlyDictionary<string, string> _values;

    public SeedCsvRow(string fileName, int line, IReadOnlyDictionary<string, string> values)
    {
        _fileName = fileName;
        _line = line;
        _values = values;
    }

    public string Text(string column) =>
        _values.TryGetValue(column, out var value) && value.Length > 0
            ? value
            : throw Error(column, "is missing");

    public bool Bool(string column) =>
        bool.TryParse(Text(column), out var value) ? value : throw Error(column, "is not true or false");

    public decimal Decimal(string column) =>
        decimal.TryParse(Text(column), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : throw Error(column, "is not a number");

    public DateOnly Date(string column) =>
        DateOnly.TryParseExact(Text(column), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
            ? value
            : throw Error(column, "is not a yyyy-MM-dd date");

    /// <summary>A <c>yyyy-MM-dd HH:mm</c> Eastern Time value.</summary>
    public DateTime EasternDateTime(string column) =>
        DateTime.TryParseExact(Text(column), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
            ? value
            : throw Error(column, "is not a yyyy-MM-dd HH:mm time");

    public TEnum Enum<TEnum>(string column)
        where TEnum : struct, Enum =>
        System.Enum.TryParse<TEnum>(Text(column), ignoreCase: false, out var value) && System.Enum.IsDefined(value)
            ? value
            : throw Error(column, $"is not a {typeof(TEnum).Name}");

    private FormatException Error(string column, string problem) =>
        new($"{_fileName} line {_line}: column '{column}' {problem}.");
}
