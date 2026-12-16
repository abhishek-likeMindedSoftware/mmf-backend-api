using System.Text;
using MyMassFuture.Application.Interfaces.Services;

namespace MyMassFuture.TestSupport;

/// <summary>
/// A stand-in for the DevExpress renderer, so tests and the demo seed in tests need no DevExpress license and stay fast. A test
/// "DOCX" is the ZIP signature followed by the document text (one paragraph per line); reading it returns that text, so the
/// placeholders found are the ones written. A render records the values it was given and returns a small fake PDF.
/// </summary>
public sealed class FakeDocumentRenderer : IDocumentRenderer
{
    /// <summary>The local file header a .docx (a ZIP package) starts with.</summary>
    private static readonly byte[] ZipSignature = [0x50, 0x4B, 0x03, 0x04];

    private static readonly byte[] FakePdf = Encoding.UTF8.GetBytes("%PDF-fake");

    public bool FailExtract { get; set; }

    public bool FailRender { get; set; }

    public IReadOnlyDictionary<string, string>? LastValues { get; private set; }

    /// <summary>A stand-in DOCX holding <paramref name="text"/>.</summary>
    public static byte[] Docx(string text) => [.. ZipSignature, .. Encoding.UTF8.GetBytes(text)];

    public Task<string> ExtractTextAsync(byte[] docx, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(docx);
        if (FailExtract || docx.Length < ZipSignature.Length || !docx.AsSpan(0, ZipSignature.Length).SequenceEqual(ZipSignature))
        {
            throw new DocumentRenderException("Unreadable.");
        }

        return Task.FromResult(Encoding.UTF8.GetString(docx, ZipSignature.Length, docx.Length - ZipSignature.Length));
    }

    public Task<byte[]> RenderPdfAsync(byte[] docx, IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken)
    {
        if (FailRender)
        {
            throw new DocumentRenderException("Export failed.");
        }

        LastValues = values;
        return Task.FromResult(FakePdf.ToArray());
    }

    public Task<byte[]> CreateDocxAsync(IReadOnlyList<string> paragraphs, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(paragraphs);
        return Task.FromResult(Docx(string.Join('\n', paragraphs)));
    }
}
