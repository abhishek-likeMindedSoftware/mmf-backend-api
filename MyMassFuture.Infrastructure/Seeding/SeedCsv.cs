using System.Globalization;
using System.Text;
using MyMassFuture.Application.Common;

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

        var records = Csv.Parse(await File.ReadAllTextAsync(path, Encoding.UTF8, cancellationToken));
        if (records.Count == 0)
        {
            return [];
        }

        var header = records[0];
        return records.Skip(1).Select((values, index) =>
        {
            if (values.Count != header.Count)
            {
                throw new FormatException($"{fileName} record {index + 2} has {values.Count} values; the header has {header.Count}.");
            }

            return new SeedCsvRow(fileName, index + 2, header.Zip(values).ToDictionary(p => p.First, p => p.Second, StringComparer.OrdinalIgnoreCase));
        }).ToList();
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
