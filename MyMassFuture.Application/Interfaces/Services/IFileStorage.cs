namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Where files are kept (student uploads, offer files, document templates): an Azure Blob container when configured,
/// else a local folder. Entities hold the returned key, never a path or URL.
/// </summary>
public interface IFileStorage
{
    /// <summary>Stores <paramref name="content"/> under <paramref name="folder"/> and returns its key.</summary>
    Task<string> SaveAsync(string folder, string fileName, Stream content, CancellationToken cancellationToken);

    /// <summary>Opens a stored file for reading; the caller disposes the stream.</summary>
    /// <exception cref="FileNotFoundException">No file has that key.</exception>
    Task<Stream> OpenReadAsync(string key, CancellationToken cancellationToken);

    /// <summary>
    /// A short-lived, read-only SAS URL the browser opens directly: PDFs and images show in the browser, other files
    /// download as <paramref name="fileName"/>. With <paramref name="download"/> every type is sent as an attachment, so the browser saves it. Null when the storage has no URLs (the local folder), so the caller streams
    /// the file instead. Check who is asking before calling: whoever holds the URL can read the file until it expires.
    /// </summary>
    /// <exception cref="FileNotFoundException">No file has that key.</exception>
    Task<Uri?> CreateReadUrlAsync(string key, string fileName, string contentType, CancellationToken cancellationToken, bool download = false) =>
        Task.FromResult<Uri?>(null);
}
