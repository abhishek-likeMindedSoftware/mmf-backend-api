using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using MyMassFuture.Application.Interfaces.Services;

namespace MyMassFuture.Infrastructure.Services;

/// <summary>
/// <see cref="IDocumentRenderer"/> with no third-party library, used while DevExpress is out of the build (MASTER_PLAN.md section
/// 10.1). It writes plain DOCX files (one paragraph per item, bold title) and reads the text of a DOCX body, headers and footers,
/// so the seed, template upload and placeholder checks work. PDF export is off: <see cref="RenderPdfAsync"/> throws a
/// <see cref="DocumentRenderException"/>, which the services already turn into a handled failure. Swap this registration back to
/// the DevExpress renderer when the packages return.
/// </summary>
public sealed class OpenXmlDocumentRenderer : IDocumentRenderer
{
    private const string ReadFailed = "The Word document could not be read.";
    private const string PdfOff = "PDF export is turned off in this build.";

    /// <summary>Title paragraph size in half-points (16 pt), for <see cref="CreateDocxAsync"/>.</summary>
    private const int TitleHalfPoints = 32;

    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    private const string ContentTypes =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>""";

    private const string RootRels =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>""";

    public Task<string> ExtractTextAsync(byte[] docx, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(docx);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            using var archive = new ZipArchive(new MemoryStream(docx, writable: false), ZipArchiveMode.Read);
            var text = new StringBuilder();
            foreach (var entry in archive.Entries.Where(IsTextPart))
            {
                using var stream = entry.Open();
                foreach (var paragraph in XDocument.Load(stream).Descendants(W + "p"))
                {
                    text.AppendLine(string.Concat(paragraph.Descendants(W + "t").Select(t => t.Value)));
                }
            }

            return Task.FromResult(text.ToString());
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Xml.XmlException)
        {
            throw new DocumentRenderException(ReadFailed, ex);
        }
    }

    public Task<byte[]> RenderPdfAsync(byte[] docx, IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken) =>
        throw new DocumentRenderException(PdfOff);

    public Task<byte[]> CreateDocxAsync(IReadOnlyList<string> paragraphs, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(paragraphs);
        if (paragraphs.Count == 0)
        {
            throw new ArgumentException("A document needs at least its title paragraph.", nameof(paragraphs));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var body = new XElement(W + "body", paragraphs.Select((text, index) => Paragraph(text, index == 0)));
        var document = new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), new XElement(W + "document", new XAttribute(XNamespace.Xmlns + "w", W), body));

        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(archive, "[Content_Types].xml", ContentTypes);
            Write(archive, "_rels/.rels", RootRels);
            Write(archive, "word/document.xml", document.Declaration + Environment.NewLine + document.Root);
        }

        return Task.FromResult(output.ToArray());
    }

    private static bool IsTextPart(ZipArchiveEntry entry) =>
        entry.FullName == "word/document.xml"
        || (entry.FullName.StartsWith("word/header", StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal))
        || (entry.FullName.StartsWith("word/footer", StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal));

    private static XElement Paragraph(string text, bool title)
    {
        var run = new XElement(W + "r");
        if (title)
        {
            run.Add(new XElement(W + "rPr", new XElement(W + "b"), new XElement(W + "sz", new XAttribute(W + "val", TitleHalfPoints))));
        }

        run.Add(new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text));
        return new XElement(W + "p", run);
    }

    private static void Write(ZipArchive archive, string name, string content)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name).Open(), new UTF8Encoding(false));
        writer.Write(content);
    }
}
