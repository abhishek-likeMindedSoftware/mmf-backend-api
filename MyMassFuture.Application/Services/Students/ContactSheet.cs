using ClosedXML.Excel;
using MyMassFuture.Application.Common;

namespace MyMassFuture.Application.Services.Students;

/// <summary>One row of a contact file. <see cref="Number"/> is the row number as the spreadsheet shows it.</summary>
internal sealed record ContactRow(int Number, string Sasid, string Email, string Phone);

/// <summary>Reads SASID, Email and Phone from the first worksheet of an .xlsx file, or from a .csv file.</summary>
internal static class ContactSheet
{
    private const int SasidLength = 10;

    /// <exception cref="FormatException">The file cannot be read or has no SASID column.</exception>
    public static List<ContactRow> Read(string fileName, Stream content)
    {
        var table = fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) ? ReadCsv(content) : ReadXlsx(content);
        if (table.Count == 0) return [];

        var header = table[0].Cells.Select(h => h.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant()).ToList();
        var sasid = header.IndexOf("SASID");
        var email = header.IndexOf("EMAIL");
        var phone = header.FindIndex(h => h is "PHONE" or "PHONENUMBER" or "MOBILEPHONE");
        if (sasid < 0 || (email < 0 && phone < 0))
        {
            throw new FormatException("The first row needs a SASID column and an Email or Phone column.");
        }

        static string At(IReadOnlyList<string> cells, int index) => index >= 0 && index < cells.Count ? cells[index].Trim() : string.Empty;

        var rows = new List<ContactRow>();
        foreach (var (number, cells) in table.Skip(1))
        {
            var id = At(cells, sasid);
            // Spreadsheets drop the leading zeros of a number.
            if (id.Length is > 0 and < SasidLength && id.All(char.IsAsciiDigit)) id = id.PadLeft(SasidLength, '0');
            var row = new ContactRow(number, id, At(cells, email), At(cells, phone));
            if (row.Sasid.Length > 0 || row.Email.Length > 0 || row.Phone.Length > 0) rows.Add(row);
        }

        return rows;
    }

    private static List<(int Number, IReadOnlyList<string> Cells)> ReadCsv(Stream content)
    {
        using var reader = new StreamReader(content);
        return Csv.Parse(reader.ReadToEnd()).Select((cells, index) => (index + 1, cells)).ToList();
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
                .Select(r => (r.RowNumber(), (IReadOnlyList<string>)Enumerable.Range(1, lastColumn).Select(c => r.Cell(c).GetFormattedString()).ToList()))
                .ToList();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new FormatException("The file is not a readable .xlsx workbook.", ex);
        }
    }
}
