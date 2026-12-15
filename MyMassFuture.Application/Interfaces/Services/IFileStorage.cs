namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Where uploaded originals are kept (offer files now, documents later): a local folder in Development and Demo, Azure
/// Blob Storage in production. Entities hold the returned key, never a path.
/// </summary>
public interface IFileStorage
{
    /// <summary>Stores <paramref name="content"/> under <paramref name="folder"/> and returns its key.</summary>
    Task<string> SaveAsync(string folder, string fileName, Stream content, CancellationToken cancellationToken);

    /// <summary>Opens a stored file for reading; the caller disposes the stream.</summary>
    /// <exception cref="FileNotFoundException">No file has that key.</exception>
    Task<Stream> OpenReadAsync(string key, CancellationToken cancellationToken);
}
