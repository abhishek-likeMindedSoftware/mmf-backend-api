using System.Text;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.API.Native;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.DocumentTemplates;

namespace MyMassFuture.Infrastructure.Services;

/// <summary>
/// <see cref="IDocumentRenderer"/> on DevExpress <see cref="RichEditDocumentServer"/> (MASTER_PLAN.md section 10.1), following
/// axcces-manager <c>LetterTemplateMergeFields</c> and <c>InvoiceGenerationService</c>: every part of the document is visited (the
/// body, each header and footer, and text boxes, which <c>Document.ReplaceAll</c> alone misses), placeholders are found with the
/// shared <see cref="DocumentPlaceholders.Pattern"/> and replaced last to first, then the document is exported to PDF.
/// </summary>
public sealed class DevExpressDocumentRenderer : IDocumentRenderer
{
    private const string ReadFailed = "The Word document could not be read.";
    private const string RenderFailed = "The Word document could not be filled and exported to PDF.";
    private const string CreateFailed = "The Word document could not be written.";

    /// <summary>Title paragraph size in points, for <see cref="CreateDocxAsync"/>.</summary>
    private const float TitleFontSize = 16f;

    private static readonly HeaderFooterType[] HeaderFooterTypes = [HeaderFooterType.First, HeaderFooterType.Odd, HeaderFooterType.Even];

    public Task<string> ExtractTextAsync(byte[] docx, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(docx);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Run(docx, ReadFailed, server =>
        {
            var text = new StringBuilder();
            ForEachPart(server.Document, part => text.AppendLine(part.GetText(part.Range)));
            return text.ToString();
        }));
    }

    public Task<byte[]> RenderPdfAsync(byte[] docx, IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(docx);
        ArgumentNullException.ThrowIfNull(values);
        cancellationToken.ThrowIfCancellationRequested();
        var lookup = values.ToDictionary(p => DocumentPlaceholders.NormalizeName(p.Key), p => ParagraphText(p.Value), StringComparer.OrdinalIgnoreCase);
        return Task.FromResult(Run(docx, RenderFailed, server =>
        {
            var document = server.Document;
            document.BeginUpdate();
            try
            {
                ForEachPart(document, part => Replace(part, lookup));
            }
            finally
            {
                document.EndUpdate();
            }

            cancellationToken.ThrowIfCancellationRequested();
            using var pdf = new MemoryStream();
            server.ExportToPdf(pdf);
            return pdf.ToArray();
        }));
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
                document.AppendText(string.Join("\r\n", paragraphs));
                var title = document.BeginUpdateCharacters(document.Paragraphs[0].Range);
                title.Bold = true;
                title.FontSize = TitleFontSize;
                document.EndUpdateCharacters(title);
            }
            finally
            {
                document.EndUpdate();
            }

            using var output = new MemoryStream();
            server.SaveDocument(output, DevExpress.XtraRichEdit.DocumentFormat.OpenXml);
            return Task.FromResult(output.ToArray());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new DocumentRenderException(CreateFailed, ex);
        }
    }

    /// <summary>Loads the DOCX and runs <paramref name="work"/>; any library failure becomes a <see cref="DocumentRenderException"/>.</summary>
    private static T Run<T>(byte[] docx, string failure, Func<RichEditDocumentServer, T> work)
    {
        try
        {
            using var server = new RichEditDocumentServer();
            using (var input = new MemoryStream(docx, writable: false))
            {
                server.LoadDocument(input, DevExpress.XtraRichEdit.DocumentFormat.OpenXml);
            }

            return work(server);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not DocumentRenderException)
        {
            throw new DocumentRenderException(failure, ex);
        }
    }

    /// <summary>Replaces the placeholders that have a value, last to first so a replacement never shifts the ranges still to do.</summary>
    private static void Replace(SubDocument part, IReadOnlyDictionary<string, string> values)
    {
        var ranges = part.FindAll(DocumentPlaceholders.Pattern);
        for (var i = ranges.Length - 1; i >= 0; i--)
        {
            var match = DocumentPlaceholders.Pattern.Match(part.GetText(ranges[i]));
            if (match.Success && values.TryGetValue(DocumentPlaceholders.NormalizeName(match.Groups[1].Value), out var value))
            {
                // Replace keeps the placeholder's character formatting.
                part.Replace(ranges[i], value);
            }
        }
    }

    /// <summary>Runs <paramref name="action"/> on the body, every header and footer, and every text box.</summary>
    private static void ForEachPart(Document document, Action<SubDocument> action)
    {
        action(document);
        foreach (Shape shape in document.Shapes)
        {
            if (shape.ShapeFormat?.TextBox?.Document is { } textBox)
            {
                action(textBox);
            }
        }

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

    /// <summary>Line breaks in a value become paragraph marks (one acknowledgment or aid line per paragraph).</summary>
    private static string ParagraphText(string? value) =>
        (value ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Replace("\n", "\r\n", StringComparison.Ordinal);
}
