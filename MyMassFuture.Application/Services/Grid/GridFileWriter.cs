using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using MyMassFuture.Application.Common;

namespace MyMassFuture.Application.Services.Grid;

/// <summary>A grid export ready to download.</summary>
public sealed record GridFile(string FileName, string ContentType, byte[] Content);

/// <summary>The export formats (DHE_CONSOLE_PLAN.md section 8.1 "Export").</summary>
public enum GridExportFormat
{
    Csv,
    Xlsx,
}

/// <summary>
/// Writes grid rows as CSV (RFC 4180, UTF-8 with a byte order mark so Excel reads accents) or XLSX (ClosedXML).
/// Headers are the fields' display names; enum values use their sentence-case labels and dates and times are shown
/// in Eastern Time, as the console shows them.
/// </summary>
public static class GridFileWriter
{
    public const string CsvContentType = "text/csv";
    public const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string DateTimeFormat = "yyyy-MM-dd HH:mm";

    private const int MaxSheetNameLength = 31;

    /// <summary>Characters that make a spreadsheet treat a text cell as a formula (CSV injection).</summary>
    private static readonly char[] FormulaStarts = ['=', '+', '-', '@', '\t', '\r'];

    public static string ContentType(GridExportFormat format) => format == GridExportFormat.Csv ? CsvContentType : XlsxContentType;

    public static string Extension(GridExportFormat format) => format == GridExportFormat.Csv ? "csv" : "xlsx";

    public static byte[] Write<TSource>(GridExportFormat format, string sheetName, IReadOnlyList<GridField<TSource>> columns, IReadOnlyList<TSource> rows) =>
        format == GridExportFormat.Csv ? Csv(columns, rows) : Xlsx(sheetName, columns, rows);

    public static byte[] Csv<TSource>(IReadOnlyList<GridField<TSource>> columns, IReadOnlyList<TSource> rows)
    {
        using var stream = new MemoryStream();
        using (var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)) { NewLine = "\r\n" })
        {
            writer.WriteLine(string.Join(',', columns.Select(c => CsvField(c.DisplayName))));
            var cells = new string[columns.Count];
            foreach (var row in rows)
            {
                for (var i = 0; i < columns.Count; i++)
                {
                    cells[i] = CsvField(Text(columns[i].Read(row)), guardFormula: columns[i].CoreType == typeof(string));
                }

                writer.WriteLine(string.Join(',', cells));
            }
        }

        return stream.ToArray();
    }

    public static byte[] Xlsx<TSource>(string sheetName, IReadOnlyList<GridField<TSource>> columns, IReadOnlyList<TSource> rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet(sheetName.Length > MaxSheetNameLength ? sheetName[..MaxSheetNameLength] : sheetName);
        for (var c = 0; c < columns.Count; c++)
        {
            sheet.Cell(1, c + 1).Value = columns[c].DisplayName;
        }

        sheet.Row(1).Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(1);

        for (var r = 0; r < rows.Count; r++)
        {
            for (var c = 0; c < columns.Count; c++)
            {
                var cell = sheet.Cell(r + 2, c + 1);
                cell.Value = CellValue(columns[c].Read(rows[r]));
                if (cell.Value.IsDateTime)
                {
                    cell.Style.DateFormat.Format = DateTimeFormat;
                }
            }
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    /// <summary>A value as export text.</summary>
    public static string Text(object? value) => value switch
    {
        null => string.Empty,
        DateTime utc => EasternTime.FromUtc(utc).ToString(DateTimeFormat, CultureInfo.InvariantCulture),
        string text => text,
        _ => GridLabels.LabelOf(value),
    };

    private static XLCellValue CellValue(object? value) => value switch
    {
        null => Blank.Value,
        string text => text,
        bool flag => flag ? GridLabels.Yes : GridLabels.No,
        DateTime utc => EasternTime.FromUtc(utc),
        DateOnly date => date.ToDateTime(TimeOnly.MinValue),
        int number => number,
        long number => number,
        short number => number,
        decimal number => number,
        double number => number,
        _ => GridLabels.LabelOf(value),
    };

    private static string CsvField(string value, bool guardFormula = false)
    {
        if (guardFormula && value.Length > 0 && Array.IndexOf(FormulaStarts, value[0]) >= 0)
        {
            value = "'" + value;
        }

        return value.AsSpan().IndexOfAny(",\"\r\n") >= 0 ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value;
    }
}
