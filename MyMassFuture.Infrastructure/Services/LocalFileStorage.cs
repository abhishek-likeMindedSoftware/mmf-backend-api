using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Shared.DTOs;

namespace MyMassFuture.Infrastructure.Services;

/// <summary>
/// Keeps uploaded originals in a local folder (<c>FileStorage:RootPath</c>, Development and Demo). Keys are
/// <c>{folder}/{yyyy}/{MM}/{guid}{extension}</c>: the uploaded name never becomes part of a path. Azure Blob Storage replaces it in production.
/// </summary>
public sealed class LocalFileStorage : IFileStorage
{
    public const string DefaultRootPath = "App_Data/files";

    private readonly string _root;
    private readonly TimeProvider _time;

    public LocalFileStorage(IOptions<FileStorageSettings> options, IHostEnvironment environment, TimeProvider time)
    {
        var configured = options.Value.RootPath;
        _root = Path.GetFullPath(string.IsNullOrWhiteSpace(configured) ? DefaultRootPath : configured, environment.ContentRootPath);
        _time = time;
    }

    public async Task<string> SaveAsync(string folder, string fileName, Stream content, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(content);
        if (folder.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
        {
            throw new ArgumentException("A storage folder is letters, digits and hyphens only.", nameof(folder));
        }

        var now = _time.GetUtcNow();
        var extension = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        if (extension.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '.'))
        {
            extension = string.Empty;
        }

        var key = $"{folder}/{now:yyyy}/{now:MM}/{Guid.NewGuid():N}{extension}";
        var path = PathOf(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 81920, useAsync: true);
        await content.CopyToAsync(file, cancellationToken);
        return key;
    }

    public Task<Stream> OpenReadAsync(string key, CancellationToken cancellationToken)
    {
        var path = PathOf(key);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("No stored file has that key.");
        }

        Stream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 81920, useAsync: true);
        return Task.FromResult(stream);
    }

    /// <summary>The full path of a key, refusing any key that would leave the root folder.</summary>
    private string PathOf(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var path = Path.GetFullPath(Path.Combine(_root, key));
        if (!path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The key is outside the storage folder.", nameof(key));
        }

        return path;
    }
}
