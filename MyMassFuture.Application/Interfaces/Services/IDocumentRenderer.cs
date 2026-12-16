namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Reads, fills and writes DOCX templates (MASTER_PLAN.md section 10.1). Implemented in Infrastructure with DevExpress
/// <c>RichEditDocumentServer</c>, so the Application layer never references DevExpress.
/// </summary>
public interface IDocumentRenderer
{
    /// <summary>
    /// The text of every part of a DOCX that can hold a placeholder: the body, every header and footer, and text boxes.
    /// </summary>
    /// <exception cref="DocumentRenderException">The bytes are not a readable Word document.</exception>
    Task<string> ExtractTextAsync(byte[] docx, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces each <c>[placeholder]</c> found in <paramref name="values"/> (names compared ignoring case and spacing) in every
    /// part of the document, and exports the result to PDF. Placeholders without a value are left as written.
    /// </summary>
    /// <exception cref="DocumentRenderException">The document could not be read or exported.</exception>
    Task<byte[]> RenderPdfAsync(byte[] docx, IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken);

    /// <summary>
    /// A new DOCX with one paragraph per item of <paramref name="paragraphs"/>; the first is the bold title. The demo seed writes
    /// the document template files with it, so no binary file sits in the repository.
    /// </summary>
    /// <exception cref="DocumentRenderException">The document could not be written.</exception>
    Task<byte[]> CreateDocxAsync(IReadOnlyList<string> paragraphs, CancellationToken cancellationToken);
}

/// <summary>A DOCX that could not be read, filled or exported. The inner exception holds the library's error.</summary>
public sealed class DocumentRenderException : Exception
{
    public DocumentRenderException()
    {
    }

    public DocumentRenderException(string message)
        : base(message)
    {
    }

    public DocumentRenderException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
