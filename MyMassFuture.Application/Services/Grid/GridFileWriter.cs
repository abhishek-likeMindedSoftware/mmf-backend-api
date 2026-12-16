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

    public static string ContentType(GridExportFormat format) => format == GridExportFormat.Csv ? CsvContentType : XlsxContentType;

    public static string Extension(GridExportFormat format) => format == GridExportFormat.Csv ? "csv" : "xlsx";

    public static byte[] Write<TSource>(GridExportFormat format, string sheetName, IReadOnlyList<GridField<TSource>> columns, IReadOnlyList<TSource> rows) =>
        format == GridExportFormat.Csv ? Csv(columns, rows) : Xlsx(sheetName, columns, rows);

    /// <summary>A table that is not a grid (a report): headers and rows of cell values, written by the same rules.</summary>
    public static byte[] WriteTable(GridExportFormat format, string sheetName, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<object?>> rows) =>
        format == GridExportFormat.Csv
            ? CsvTable(headers, rows.Count, (r, c) => rows[r][c])
            : XlsxTable(sheetName, headers, rows.Count, (r, c) => rows[r][c]);

    public static byte[] Csv<TSource>(IReadOnlyList<GridField<TSource>> columns, IReadOnlyList<TSource> rows) =>
        CsvTable(columns.Select(c => c.DisplayName).ToList(), rows.Count, (r, c) => columns[c].Read(rows[r]));

    public static byte[] Xlsx<TSource>(string sheetName, IReadOnlyList<GridField<TSource>> columns, IReadOnlyList<TSource> rows) =>
        XlsxTable(sheetName, columns.Select(c => c.DisplayName).ToList(), rows.Count, (r, c) => columns[c].Read(rows[r]));

    /// <summary>Text cells are guarded against spreadsheet formulas; numbers and dates are written as they are.</summary>
    private static byte[] CsvTable(IReadOnlyList<string> headers, int rowCount, Func<int, int, object?> cell)
    {
        using var stream = new MemoryStream();
        using (var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)) { NewLine = "\r\n" })
        {
            writer.WriteLine(string.Join(',', headers.Select(h => CsvField(h))));
            var cells = new string[headers.Count];
            for (var r = 0; r < rowCount; r++)
            {
                for (var c = 0; c < headers.Count; c++)
                {
                    var value = cell(r, c);
                    cells[c] = CsvField(Text(value), guardFormula: value is string);
                }

                writer.WriteLine(string.Join(',', cells));
            }
        }

        return stream.ToArray();
    }

    private static byte[] XlsxTable(string sheetName, IReadOnlyList<string> headers, int rowCount, Func<int, int, object?> cellValue)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet(sheetName.Length > MaxSheetNameLength ? sheetName[..MaxSheetNameLength] : sheetName);
        for (var c = 0; c < headers.Count; c++)
        {
            sheet.Cell(1, c + 1).Value = headers[c];
        }

        sheet.Row(1).Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(1);

        for (var r = 0; r < rowCount; r++)
        {
            for (var c = 0; c < headers.Count; c++)
            {
                var cell = sheet.Cell(r + 2, c + 1);
                cell.Value = CellValue(cellValue(r, c));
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

    private static string CsvField(string value, bool guardFormula = false) => MyMassFuture.Application.Common.Csv.Field(value, guardFormula);
}
