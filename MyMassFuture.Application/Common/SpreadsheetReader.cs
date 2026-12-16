using System.Globalization;
using ClosedXML.Excel;

namespace MyMassFuture.Application.Common;

/// <summary>Rules every spreadsheet import shares: the file type and size, and the row limit text.</summary>
internal static class ImportFile
{
    public const long MaxBytes = 5 * 1024 * 1024;

    /// <summary>Why the file cannot be read at all, or null when it can be tried.</summary>
    public static string? Problem(string fileName, long length)
    {
        if (!fileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) && !fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            return "Choose an .xlsx or .csv file.";
        }

        return length is <= 0 or > MaxBytes ? "The file is empty or larger than 5 MB." : null;
    }
}

/// <summary>Reads the lines of the first worksheet of an .xlsx file, or of a .csv file.</summary>
internal static class SpreadsheetReader
{
    private const string IsoDate = "yyyy-MM-dd";

    /// <summary>Each non-blank line with its row number as the spreadsheet shows it.</summary>
    /// <exception cref="FormatException">The file cannot be read.</exception>
    public static List<(int Number, IReadOnlyList<string> Cells)> Read(string fileName, Stream content) =>
        fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) ? ReadCsv(content) : ReadXlsx(content);

    private static List<(int Number, IReadOnlyList<string> Cells)> ReadCsv(Stream content)
    {
        try
        {
            using var reader = new StreamReader(content);
            return Csv.Parse(reader.ReadToEnd()).Select((cells, index) => (index + 1, cells)).ToList();
        }
        catch (FormatException ex)
        {
            throw new FormatException("The file is not a readable .csv file.", ex);
        }
    }

    private static List<(int Number, IReadOnlyList<string> Cells)> ReadXlsx(Stream content)
    {
        try
        {
            using var copy = new MemoryStream();
            content.CopyTo(copy);
            copy.Position = 0;
            using var workbook = new XLWorkbook(copy);
            var sheet = workbook.Worksheet(1);
            var lastColumn = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
            return sheet.RowsUsed()
                .Select(r => (r.RowNumber(), (IReadOnlyList<string>)Enumerable.Range(1, lastColumn).Select(c => CellText(r.Cell(c))).ToList()))
                .ToList();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new FormatException("The file is not a readable .xlsx workbook.", ex);
        }
    }

    /// <summary>Dates as yyyy-MM-dd, so the display format of the sheet cannot change what a date means.</summary>
    private static string CellText(IXLCell cell) =>
        cell.DataType == XLDataType.DateTime ? cell.GetDateTime().ToString(IsoDate, CultureInfo.InvariantCulture) : cell.GetFormattedString().Trim();
}

/// <summary>One data row of a <see cref="SheetTable"/>.</summary>
internal sealed class SheetRow
{
    private readonly IReadOnlyList<string> _cells;
    private readonly IReadOnlyDictionary<string, int> _columns;

    public SheetRow(int number, IReadOnlyList<string> cells, IReadOnlyDictionary<string, int> columns)
    {
        Number = number;
        _cells = cells;
        _columns = columns;
    }

    /// <summary>The row number as the spreadsheet shows it.</summary>
    public int Number { get; }

    /// <summary>The trimmed cell under the first of these columns the file has; empty when the cell or column is missing.</summary>
    public string Get(params string[] columns)
    {
        foreach (var column in columns)
        {
            if (_columns.TryGetValue(column, out var index))
            {
                return index < _cells.Count ? _cells[index].Trim() : string.Empty;
            }
        }

        return string.Empty;
    }
}

/// <summary>A sheet with a heading row. Headings match without case, spaces, hyphens or underscores (<c>Short name</c> is <c>SHORTNAME</c>).</summary>
internal sealed class SheetTable
{
    private SheetTable(IReadOnlyDictionary<string, int> columns, IReadOnlyList<SheetRow> rows)
    {
        Columns = columns;
        Rows = rows;
    }

    public IReadOnlyDictionary<string, int> Columns { get; }

    /// <summary>The rows under the headings, blank rows left out.</summary>
    public IReadOnlyList<SheetRow> Rows { get; }

    /// <summary>The key a heading or name matches by: its letters and digits in upper case.</summary>
    public static string Key(string heading) => new(heading.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    /// <summary>True when the file has any of these columns.</summary>
    public bool Has(params string[] columns) => columns.Any(Columns.ContainsKey);

    /// <exception cref="FormatException">The file cannot be read or has no heading row.</exception>
    public static SheetTable Read(string fileName, Stream content)
    {
        var lines = SpreadsheetReader.Read(fileName, content);
        if (lines.Count == 0) throw new FormatException("The file has no heading row.");

        var columns = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < lines[0].Cells.Count; i++)
        {
            var key = Key(lines[0].Cells[i]);
            if (key.Length > 0) columns.TryAdd(key, i);
        }

        var rows = lines.Skip(1)
            .Where(line => line.Cells.Any(cell => cell.Trim().Length > 0))
            .Select(line => new SheetRow(line.Number, line.Cells, columns))
            .ToList();
        return new SheetTable(columns, rows);
    }
}

/// <summary>Parses the cell values the imports share.</summary>
internal static class SheetValues
{
    private static readonly string[] DateFormats = ["yyyy-MM-dd", "M/d/yyyy"];
    private static readonly string[] Yes = ["YES", "Y", "TRUE", "1"];
    private static readonly string[] No = ["NO", "N", "FALSE", "0"];

    public static string? Clean(string value) => value.Length == 0 ? null : value;

    public static bool TryDate(string text, out DateOnly value) =>
        DateOnly.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);

    public static bool TryBool(string text, out bool value)
    {
        var key = text.Trim().ToUpperInvariant();
        value = Yes.Contains(key, StringComparer.Ordinal);
        return value || No.Contains(key, StringComparer.Ordinal);
    }

    /// <summary>An enum by name, ignoring case, spaces and hyphens ("Community college"); numbers are not names.</summary>
    public static bool TryEnum<T>(string text, out T value)
        where T : struct, Enum
    {
        var key = SheetTable.Key(text);
        foreach (var name in Enum.GetNames<T>())
        {
            if (SheetTable.Key(name) == key)
            {
                value = Enum.Parse<T>(name);
                return true;
            }
        }

        value = default;
        return false;
    }

    /// <summary>The name as a web address part: lower case words separated by single hyphens.</summary>
    public static string Slug(string text)
    {
        var words = new string(text.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join('-', words);
    }
}
