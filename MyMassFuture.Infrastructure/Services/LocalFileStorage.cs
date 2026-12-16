using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Shared.DTOs;

namespace MyMassFuture.Infrastructure.Services;

/// <summary>
/// Keeps files in a local folder (<c>FileStorage:RootPath</c>) when <c>AzureBlobSettings</c> has no connection string.
/// Keys come from <see cref="StorageKeys"/>.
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
        ArgumentNullException.ThrowIfNull(content);
        var key = StorageKeys.Create(folder, fileName, _time.GetUtcNow());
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
