using System.Text;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.API.Native;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.DocumentTemplates;
using RichEditFormat = DevExpress.XtraRichEdit.DocumentFormat;

namespace MyMassFuture.Infrastructure.Services;

/// <summary>
/// <see cref="IDocumentRenderer"/> on DevExpress <c>RichEditDocumentServer</c> (MASTER_PLAN.md section 10.1), the same engine and
/// version as axcces-manager <c>ProfileSnapshotWordFiller</c>. It reads the body, headers and footers of a DOCX, fills
/// <c>[Placeholder]</c> fields in each of them and exports to PDF. The DevExpress license key stays outside the repository
/// (user-level NuGet config and CI secrets). Each call uses its own server, so the renderer is safe as a singleton.
/// </summary>
public sealed class DevExpressDocumentRenderer : IDocumentRenderer
{
    private const string ReadFailed = "The Word document could not be read.";
    private const string RenderFailed = "The letter could not be exported to PDF.";
    private const string CreateFailed = "The Word document could not be written.";

    /// <summary>Title paragraph size in points, for <see cref="CreateDocxAsync"/>.</summary>
    private const float TitleFontSize = 16f;

    private static readonly HeaderFooterType[] HeaderFooterTypes = [HeaderFooterType.First, HeaderFooterType.Odd, HeaderFooterType.Even];

    public Task<string> ExtractTextAsync(byte[] docx, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(docx);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            using var server = Load(docx);
            var text = new StringBuilder();
            ForEachPart(server.Document, part => text.AppendLine(part.GetText(part.Range)));
            return Task.FromResult(text.ToString());
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not DocumentRenderException)
        {
            throw new DocumentRenderException(ReadFailed, ex);
        }
    }

    public Task<byte[]> RenderPdfAsync(byte[] docx, IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(docx);
        ArgumentNullException.ThrowIfNull(values);
        cancellationToken.ThrowIfCancellationRequested();

        var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in values)
        {
            byName.TryAdd(DocumentPlaceholders.NormalizeName(name), value);
        }

        try
        {
            using var server = Load(docx);
            var document = server.Document;
            document.BeginUpdate();
            try
            {
                ForEachPart(document, part => Fill(part, byName));
            }
            finally
            {
                document.EndUpdate();
            }

            using var pdf = new MemoryStream();
            server.ExportToPdf(pdf);
            return Task.FromResult(pdf.ToArray());
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not DocumentRenderException)
        {
            throw new DocumentRenderException(RenderFailed, ex);
        }
    }

    public Task<byte[]> CreateDocxAsync(IReadOnlyList<string> paragraphs, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(paragraphs);
        if (paragraphs.Count == 0)
        {
            throw new ArgumentException("A document needs at least its title paragraph.", nameof(paragraphs));
        }

        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            using var server = new RichEditDocumentServer();
            var document = server.Document;
            document.BeginUpdate();
            try
            {
                document.AppendText(string.Join(Environment.NewLine, paragraphs));
            }
            finally
            {
                document.EndUpdate();
            }

            var title = document.BeginUpdateCharacters(document.Paragraphs[0].Range);
            title.Bold = true;
            title.FontSize = TitleFontSize;
            document.EndUpdateCharacters(title);

            using var output = new MemoryStream();
            server.SaveDocument(output, RichEditFormat.OpenXml);
            return Task.FromResult(output.ToArray());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new DocumentRenderException(CreateFailed, ex);
        }
    }

    private static RichEditDocumentServer Load(byte[] docx)
    {
        var server = new RichEditDocumentServer();
        try
        {
            using var input = new MemoryStream(docx, writable: false);
            if (!server.LoadDocument(input, RichEditFormat.OpenXml))
            {
                throw new DocumentRenderException(ReadFailed);
            }

            return server;
        }
        catch
        {
            server.Dispose();
            throw;
        }
    }

    /// <summary>Replaces placeholders last to first, so one replacement never shifts the ranges still to do.</summary>
    private static void Fill(SubDocument part, IReadOnlyDictionary<string, string> values)
    {
        var ranges = part.FindAll(DocumentPlaceholders.Pattern);
        for (var i = ranges.Length - 1; i >= 0; i--)
        {
            var match = DocumentPlaceholders.Pattern.Match(part.GetText(ranges[i]));
            if (match.Success && values.TryGetValue(DocumentPlaceholders.NormalizeName(match.Groups[1].Value), out var value))
            {
                part.Replace(ranges[i], value);
            }
        }
    }

    /// <summary>Runs <paramref name="action"/> on the body and on every header and footer.</summary>
    private static void ForEachPart(Document document, Action<SubDocument> action)
    {
        action(document);
        foreach (Section section in document.Sections)
        {
            foreach (var type in HeaderFooterTypes)
            {
                if (section.HasHeader(type))
                {
                    var header = section.BeginUpdateHeader(type);
                    try
                    {
                        action(header);
                    }
                    finally
                    {
                        section.EndUpdateHeader(header);
                    }
                }

                if (section.HasFooter(type))
                {
                    var footer = section.BeginUpdateFooter(type);
                    try
                    {
                        action(footer);
                    }
                    finally
                    {
                        section.EndUpdateFooter(footer);
                    }
                }
            }
        }
    }
}
