using System.Collections.Concurrent;
using MyMassFuture.Application.Interfaces.Services;

namespace MyMassFuture.TestSupport;

/// <summary>An <see cref="IFileStorage"/> that keeps files in memory, for service and seed tests.</summary>
public sealed class InMemoryFileStorage : IFileStorage
{
    private readonly ConcurrentDictionary<string, byte[]> _files = new(StringComparer.Ordinal);

    public IReadOnlyCollection<string> Keys => _files.Keys.ToList();

    public async Task<string> SaveAsync(string folder, string fileName, Stream content, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        var key = $"{folder}/{Guid.NewGuid():N}{Path.GetExtension(fileName)}";
        _files[key] = buffer.ToArray();
        return key;
    }

    public Task<Stream> OpenReadAsync(string key, CancellationToken cancellationToken) =>
        _files.TryGetValue(key, out var bytes)
            ? Task.FromResult<Stream>(new MemoryStream(bytes, writable: false))
            : throw new FileNotFoundException("No stored file has that key.");
}
