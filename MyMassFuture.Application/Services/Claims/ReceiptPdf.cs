using System.Globalization;
using System.Text;

namespace MyMassFuture.Application.Services.Claims;

/// <summary>A one-page text PDF for the claim receipt: the student keeps it, so it needs no layout and no library.</summary>
internal static class ReceiptPdf
{
    private const int PageWidth = 612;
    private const int PageHeight = 792;
    private const int Margin = 72;
    private const int TitleSize = 20;
    private const int BodySize = 12;
    private const int LineHeight = 20;

    public static byte[] Create(string title, IReadOnlyList<string> lines)
    {
        var content = new StringBuilder();
        content.Append(CultureInfo.InvariantCulture, $"BT /F2 {TitleSize} Tf {Margin} {PageHeight - Margin} Td ({Escape(title)}) Tj ET\n");
        var y = PageHeight - Margin - 40;
        foreach (var line in lines)
        {
            content.Append(CultureInfo.InvariantCulture, $"BT /F1 {BodySize} Tf {Margin} {y} Td ({Escape(line)}) Tj ET\n");
            y -= LineHeight;
        }

        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PageWidth} {PageHeight}] /Resources << /Font << /F1 4 0 R /F2 5 0 R >> >> /Contents 6 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>",
            $"<< /Length {content.Length} >>\nstream\n{content}endstream",
        };

        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = pdf.Length;
        pdf.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) pdf.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        pdf.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(pdf.ToString());
    }

    /// <summary>Latin-1 text with the three characters a PDF string reserves escaped; anything outside Latin-1 becomes a question mark.</summary>
    private static string Escape(string text)
    {
        var sb = new StringBuilder();
        foreach (var c in text)
        {
            if (c is '(' or ')' or '\\') sb.Append('\\').Append(c);
            else sb.Append(c <= 255 && !char.IsControl(c) ? c : '?');
        }

        return sb.ToString();
    }
}
